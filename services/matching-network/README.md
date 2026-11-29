# matching-network (Go), port 8085

Ranks investors and other founders for a user, and manages connection requests. Database `matching_db`, role `svc_matching`. Uses Redis for caching (from C-01). Why Go: [ADR-0002](../../docs/adr/0002-go-for-matching-service.md).

```
services/matching-network/
  go.mod                      module github.com/hrithikmudgil/founderos/services/matching-network (Go 1.24+)
  cmd/server/                 main: config, migrations, consumer, HTTP server, graceful shutdown
  internal/config/            environment variables; Npgsql-style DB_CONNECTION converted for pgx
  internal/events/            event envelope, idempotent inbox, RabbitMQ consumer and publisher
  internal/matching/          domain: projected profile, scoring and ranking (no I/O)
  internal/projection/        identity.profile-updated.v1 -> profiles table
  internal/store/             PostgreSQL: embedded SQL migrations (migrations/*.sql), queries
  internal/api/               chi router, JWT, correlation id, problem+json, /healthz /readyz /metrics
  internal/observability/     Prometheus metrics (same names as the .NET services)
  internal/integration/       tests against real PostgreSQL and RabbitMQ (skipped without them)
```

**Endpoints** (through the gateway, which forwards the path unchanged):

| Method and path | Purpose | Backlog |
|---|---|---|
| `GET /api/matching/investors` | investors ranked for the calling founder, with per-factor explanation | A-06 (done, simple score); B-03 adds filters `sector`, `stage`, `city`, `productId` |
| `GET /api/matching/founders` | same for Offers/Asks matching between founders | B-03 |
| `POST /api/connections` | send a request (`toUserId`, `message`) | B-04 |
| `PATCH /api/connections/{id}` | `{ "action": "accept" \| "reject" }` | B-04 |
| `GET /api/connections` | filter by `status` | B-04 |

**Data:** a read-only projection of public profile data, built from `identity.profile-updated.v1` (intentionally cross-tenant, see ADR-0001), plus connection requests (B-04).

**Scoring** (every factor in [0, 1], weights sum to 1, weights come from configuration, score = 100 x weighted sum):

```
investor:  S = 100 * (w1*Sector + w2*Stage + w3*TicketFit + w4*Geography)
founder:   S = 100 * (w1*OA(a,b) + w2*Sector + w3*Stage + w4*City)
OA(a,b)  = 1/2 * ( |Offers(a) ∩ Asks(b)| / |Asks(b)| + |Offers(b) ∩ Asks(a)| / |Asks(a)| )
```

Return the factor values with each match so the UI can explain it. Guard against empty sets (treat the term as 0).

**Caching:** `CACHE_MODE=off|ttl|event`; with `event`, `identity.profile-updated.v1` invalidates affected keys. Expose hit and miss counters. (C-01)

**Events published:** `network.connection-requested.v1`, `network.connection-accepted.v1` (B-04). The event envelope must match `contracts/events/envelope.schema.json`; de-duplicate consumed events by id.

**Backlog:** A-06 (skeleton, projection, simple ranking; done), B-03 (strategies, filters), B-04 (connections), C-01 (cache modes).

## Investor ranking (A-06)

`GET /api/matching/investors?limit=20&offset=0` needs a token. `limit` is 1 to 100 (default 20), `offset` 0 or more.

| Response | When |
|---|---|
| 200 `{ items, total, limit, offset, weights }` | the caller is a founder whose profile has reached the projection |
| 400 problem with `errors.limit` / `errors.offset` | bad paging values |
| 401 problem (`WWW-Authenticate: Bearer`) | missing, invalid or expired token (fail closed) |
| 403 problem | the caller's role is not `Founder` |
| 409 problem | no founder profile has been projected for the caller yet (profile never saved, or the event is still in flight; retry after a few seconds) |

Each item: `userId`, `displayName`, `city?`, `bio?`, `sectors[]`, `stages[]`, `ticketMin?`, `ticketMax?`, `geographies[]`, `completeness`, `score` (0 to 100, 2 decimals) and `factors { sector, stage, geography }` (each 0 or 1). Absent optional fields are omitted.

**A-06 rule** (simple, fixed weights; B-03 makes them configurable and adds TicketFit):

| Factor | 1 when | Weight |
|---|---|---|
| `sector` | the founder's `sector` is one of the investor's `sectors` | 0.5 |
| `stage` | the founder's `stage` is one of the investor's `stages` | 0.3 |
| `geography` | the founder's `city` is one of the investor's `geographies` | 0.2 |

Text is compared trimmed and case-insensitively; a missing value or an empty list gives 0. TicketFit is not computed yet because nothing tells matching how much the founder wants to raise; its weight is 0 in A-06. Ties are broken by completeness (higher first), then display name, then user id, so the order is stable. Ranking runs in memory over all projected investors (a few thousand rows at most, product brief); B-03 moves filters into SQL and C-01 caches the result.

## Events: the Go side of `contracts/events`

`internal/events` mirrors the .NET shared library (`services/_shared`, Founderos.Common) on the wire:

| Concern | Behaviour (same as .NET) |
|---|---|
| Envelope | `id` (UUID), `type` (`<producer>.<name>.v<N>`, same regex as the schema), `occurredAt`, `producer`, `correlationId`, `tenantId` (always written, `null` when absent), `data` (object). Parse rejects a missing field, a nil or non-UUID id, a bad type, a blank producer and non-object data; unknown top-level fields are ignored. Written times are RFC 3339 UTC (`...Z`); read times accept any offset |
| Data | Decode with `Envelope.DecodeData`. Use `events.Timestamp`, not `time.Time`, for date-times in data: .NET escapes `+` as `\u002B` inside strings (`"...34.56\u002B00:00"`), which `time.Time` cannot decode before Go 1.27 (1.27 handles it; `Timestamp` works on both). A body captured from identity-profile is in `internal/projection/testdata/` |
| Topology | Topic exchange `founderos.events`; durable queue `matching-network` bound to each handled type, with `x-dead-letter-exchange=founderos.events.dlx` and `x-dead-letter-routing-key=matching-network`; queue `matching-network.dlq` bound to the dead-letter exchange; prefetch 16 |
| Idempotency | `processed_events (event_id, type, processed_at)` row and the handler's changes commit in one transaction; a known id is acknowledged as `duplicate` without running the handler. The insert comes first, so a concurrent duplicate waits on the row lock and is then skipped |
| Failures | Invalid body: rejected, straight to the DLQ. Handler error: requeued once; on the redelivery, dead-lettered. Unregistered type: acknowledged as `ignored` |
| Publishing | `Publisher` sets message id, type, correlation id, `application/json`, `utf-8`, persistent, and waits for the broker confirm. B-04 puts it behind a transactional outbox; A-06 only uses it in tests |
| Metrics | `founderos_events_consumed_total{type,result}` with `handled`, `duplicate`, `ignored`, `failed`, `invalid`; `founderos_events_published_total{type}` |

The projection keeps the newest profile per user: an event whose `updatedAt` is older than the stored row is recorded as processed but does not overwrite it, since at-least-once delivery does not keep order.

## Configuration

Environment variables only:

| Variable | Required | Notes |
|---|---|---|
| `DB_CONNECTION` | yes | Same Npgsql form as the .NET services (`Host=...;Port=...;Database=matching_db;Username=svc_matching;Password=...`), converted for pgx. A `postgres://` URL or libpq `key=value` string also works. Npgsql-only pool options are ignored; an unknown key stops start-up. Quoted values (`Password="a;b"`) are not supported |
| `RABBITMQ_URL` | yes | `amqp://user:pass@host:5672/` |
| `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY` | yes | Same as the gateway; key at least 32 characters. HS256 only, 30 s clock skew, claims `sub`, `role`, `tid` |
| `HTTP_PORT` | no | Default 8085. New variable for this Go service (the .NET services use `ASPNETCORE_HTTP_PORTS`) |

Missing or invalid values stop the service at start-up with one message naming each. `REDIS_URL` and `CACHE_MODE` are not read yet (C-01). Migrations are applied at start-up under an advisory lock (retried for about a minute while PostgreSQL starts) and recorded in `schema_migrations`.

`/healthz` is liveness (no checks). `/readyz` checks `database` (ping) and `rabbitmq` (connection open), 3 s each, and answers 503 when one fails, with the same JSON shape as the .NET services. `/metrics` has `http_request_duration_seconds{method,endpoint,code}` (endpoint is the route pattern), `http_requests_in_progress`, the event counters and the Go runtime metrics. Logs are JSON lines on stdout with `correlationId` (request lines skip the probes and `/metrics`).

## Run locally

```bash
cp .env.example .env && docker compose up -d postgres rabbitmq     # from the repository root
cd services/matching-network
set -a; . ../../.env; set +a
export DB_CONNECTION="Host=localhost;Port=5432;Database=matching_db;Username=svc_matching;Password=svc_matching_dev"
export RABBITMQ_URL="amqp://founderos:founderos_dev@localhost:5672/"
go run ./cmd/server
```

Tests (unit tests need nothing; the integration tests need the two containers above):

```bash
go vet ./... && go test ./...
FOUNDEROS_TEST_DATABASE_URL="Host=localhost;Port=5432;Database=matching_db;Username=svc_matching;Password=svc_matching_dev" \
FOUNDEROS_TEST_RABBITMQ_URL="amqp://founderos:founderos_dev@localhost:5672/" go test -count=1 ./...
```

The integration tests create a throw-away schema per test, run the real migrations in it and drop it afterwards; the RabbitMQ test uses its own queue name. CI runs them against PostgreSQL and RabbitMQ service containers.

New migration: add `internal/store/migrations/NNNN_name.sql` (applied in name order, each once, in its own transaction).

## Not here yet

- Discovery filters, founder matching, configurable weights, TicketFit (B-03); connections and the outbox for published events (B-04); `CACHE_MODE` (C-01); `RESILIENCE_MODE` (C-03); OpenAPI at `/swagger` (B-08); Dockerfile (A-09).
- `product.created.v1` is listed as consumed by matching-network in the catalogue; A-06 does not bind to it yet (B-03 needs it for `productId`).
