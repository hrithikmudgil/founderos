# Status

Last updated: 2026-11-29

## Now

**A-01 to A-09 are merged.** **A-10 (Seed v1) is in review** on branch `feat/a-10-seed` (below); it is the last Sprint A item ([plan.md](plan.md)), so Sprint B (B-01 onwards) can start after it. Shared library usage: [services/_shared/README.md](../services/_shared/README.md); gateway: [services/gateway/README.md](../services/gateway/README.md).

**A-02 (Identity & Profile)** (merged): register, login, refresh with rotation and reuse detection, `GET /me`, `GET`/`PUT /profile` for founders, investors and mentors, a tenant per account, profile completeness, EF Core migration, and `identity.user-registered.v1` / `identity.profile-updated.v1` through the outbox. Details: [services/identity-profile/README.md](../services/identity-profile/README.md).

**A-04 (Product & Feedback core)** (merged): tenant-scoped product CRUD under `/api/products` (founders create; other tenants get 404), `Idempotency-Key` on `POST /api/products`, the dropdown lists under `/api/lookups`, EF Core migration, and `product.created.v1` through the outbox. Details: [services/product-feedback/README.md](../services/product-feedback/README.md).

**A-05 (Notification)** (merged): consumes `identity.user-registered.v1` (queue `notification`, idempotent by event id plus a unique `(source_event_id, user_id)` index) and creates a welcome notification with a next step for the role, plus a welcome e-mail through an e-mail outbox table (`email_messages`) that a background sender delivers over SMTP with retries and back-off (Mailpit in dev). `GET /api/notifications[?unread=true&limit=]` and `PATCH /api/notifications/{id}/read` (204, 404 for others' ids), filtered by tenant and user. EF Core migration, 39 tests, and a manual end-to-end run (register through the gateway, notification listed, e-mail in Mailpit, e-mail retried while Mailpit was stopped). Details: [services/notification/README.md](../services/notification/README.md).

**A-08 (Web shell)** (merged): Vue 3 + Vite + TypeScript + Pinia + Vue Router + Tailwind 4. Landing, register, login, profile (founder and investor sections, completeness), add product with lookup dropdowns, my products, notifications with an unread badge. API client with in-memory tokens, one shared in-flight refresh, problem+json field errors and `Idempotency-Key` on product create. 25 vitest tests. Details: [web/README.md](../web/README.md).

**A-06 (Matching & Network skeleton, Go)** (merged): Go 1.24 service on port 8085 with chi, pgx and amqp091-go. Consumes `identity.profile-updated.v1` into a cross-tenant `profiles` projection (newest `updatedAt` wins), de-duplicating by event id in `processed_events` (same table, queue topology and requeue-once/dead-letter rules as the .NET consumer). `GET /api/matching/investors` ranks investors for the calling founder with a simple fixed score (sector 0.5, stage 0.3, geography 0.2) and per-factor explanation. JWT, correlation id, problem+json, `/healthz` `/readyz` `/metrics`, embedded SQL migrations. Unit tests plus integration tests against PostgreSQL and RabbitMQ (CI runs both as service containers). Verified end to end through the gateway with identity-profile. Details: [services/matching-network/README.md](../services/matching-network/README.md).

**A-07 (AI Advisor skeleton)** (merged): `IAnalysisProvider` with `RulesProvider` (deterministic templates) and `MockProvider` (`AI_MOCK_LATENCY_MS`, `AI_MOCK_ERROR_RATE`), a provider chain with plain fallback (`AI_PROVIDER_CHAIN`; `gemini` is accepted but skipped until B-05), `POST /api/ai/analyses` (202 and a job id, founders only, `Idempotency-Key`) and `GET /api/ai/analyses/{id}` (tenant-scoped), jobs in PostgreSQL run by a background worker (conditional claim, lease recovery), and a Redis result cache keyed by the SHA-256 of the normalised input. `AI_PIPELINE_MODE` `sync|async|async-cache|full` switches inline processing and the cache; mode and chain are on `/metrics`. EF Core migration, 42 tests, and a manual end-to-end run through the gateway with identity-profile, PostgreSQL and Redis. Details: [services/ai-advisor/README.md](../services/ai-advisor/README.md).

**A-09 (Containers)** (merged): a Dockerfile per service and for the web app (multi-stage; .NET on `aspnet:10.0-alpine`, Go static binary on `alpine:3.22`, web on unprivileged nginx at port 5173), all non-root with a `HEALTHCHECK` on `/readyz` (web: `/healthz`). Compose profile `apps` starts the five services after PostgreSQL and RabbitMQ (and Redis, Mailpit where used) are healthy, the gateway after all five services are healthy, and the web app after the gateway. CI job `images` builds every image, starts the stack and runs `deploy/compose-smoke.sh` (register, log in, profiles, lookups, add product with idempotent replay, welcome notification and Mailpit e-mail, investor ranked by matching-network, AI analysis, web app and CORS preflight, all through the gateway). Run in a cloud session: all 11 containers healthy about 26 s after `up` on a clean volume, smoke test 30/30 passed four times (including after restarting every app container). Fixed on the way: the RabbitMQ health check (`ping` passed before port 5672 accepted connections, so every consumer logged "connection refused" at start; now `check_port_connectivity`). Details: [deploy/README.md](../deploy/README.md).

**A-10 (Seed v1) is in review** on branch `feat/a-10-seed`: `deploy/seed/seed.sh` (bash, curl, jq) loads `deploy/seed/seed-v1.json` through the gateway only: 4 demo investors and 4 demo founders (register, or log in when the e-mail exists; save the profile), a 1 s pause for `identity.profile-updated.v1`, 5 products (skipped when the name exists; `Idempotency-Key: seed-v1-<key>`), then the top 3 investors for each founder. The data gives every founder one investor at score 100 and lower scores for visible reasons. A 429 from the gateway is retried after `Retry-After`. Demo accounts use the password `Demo-Passw0rd!`. CI job `images` runs the seed after the smoke test. Short demo script: [demo.md](demo.md). Run in a cloud session: fresh stack 8 registered, 5 products, every founder ranked, about 3 s; a re-run logs in and skips everything (one 60 s rate-limit wait); smoke then seed on a clean volume both passed; seeded founder logged in through the web app (profile, products, welcome notification shown); 8 welcome e-mails in Mailpit.

Notes for the next sessions:

- **Notification (A-05)** returns the shape the web app already expects (a bare list of `{ id, type, title, body, createdAt, readAt }`, newest first), so no web change was needed. Without `SMTP_HOST` e-mail is off and only in-app notifications are created; `.env.example` now sets `SMTP_HOST=localhost`, `SMTP_PORT=1025`. B-04 adds handlers for the `network.connection-*` events through the same `Notifier` (in-app plus queued e-mail). Metrics: `founderos_notifications_created_total{type}`, `founderos_emails_total{result}`.
- The web app keeps tokens in memory only, so a page reload logs the user out (by design, web/README.md).
- **The gateway forwards paths unchanged.** Services map the full public path, for example `POST /api/identity/login`, `GET /api/notifications` (A-02, A-04 to A-07).
- Only `/api/identity/register`, `/login`, `/refresh` are anonymous. Everything else needs a token, including `/api/lookups/**`.
- New gateway variables: `IDENTITY_URL`, `PRODUCT_URL`, `AI_URL`, `NOTIFICATION_URL`, `MATCHING_URL` (required), `CORS_ORIGINS`, `RATE_LIMIT_AUTH_PER_MINUTE`, `RATE_LIMIT_API_PER_MINUTE` (optional). Load tests (D-01) must raise `RATE_LIMIT_API_PER_MINUTE` or spread requests over many users.
- The data schemas of both `identity.*` events are now committed in `contracts/events/schemas/`, with an example of each. matching-network (A-06) should project `identity.profile-updated.v1` from that schema. The event carries the full public profile every time (no e-mail), and nulls are omitted.
- Stages are a fixed list: `idea`, `mvp`, `pre-seed`, `seed`, `series-a`, `series-b`, `growth`. Other text values (sector, city, offers, asks) are free text; compare them case-insensitively.
- Refresh tokens rotate on each refresh, and reusing an old one logs the user out everywhere. The web client (A-08) must share one in-flight refresh.
- Producers call `modelBuilder.AddOutbox()`, consumers `modelBuilder.AddInbox()`, then create their own migration; the tables live in each service's database.
- Experiment toggles are read with `configuration.GetMode(...)`, which also puts the active mode on `/metrics` (`founderos_mode`).
- **Lookups (A-04)** are fixed code lists, all lower-case slugs: `GET /api/lookups` returns `{ categories, targetMarkets, businessGoals, perspectives }`, each `[{ code, label, description? }]`; `GET /api/lookups/{categories|target-markets|business-goals|perspectives}` returns one list. Products store and events carry the `code`. The web app (A-08) should load `/api/lookups` once and show `label`. Perspective codes for B-01: `design`, `technical`, `price`, `sustainability`, `investor`.
- `product.created.v1` schema and example are committed (`productId`, `ownerId`, `name`, `tagline?`, `category`, `targetMarket`, `goals[]`, `createdAt`). Consumers (A-06, A-07) should accept unknown codes, since new codes may be added within v1.
- `POST /api/products` honours `Idempotency-Key` (replay is 201 with `Idempotent-Replayed: true`, different body 422). The table `idempotency_keys` (tenant, scope, key) can be reused for other create endpoints (B-01, C-03).
- Product tests run on SQLite, which cannot sort `DateTimeOffset`; `ProductDb` stores UTC ticks there only (PostgreSQL keeps `timestamptz`).
- **.NET escapes `+` as `\u002B` inside JSON strings** (seen in `identity.profile-updated.v1` `data.updatedAt`: `"...34.56\u002B00:00"`). Valid JSON, but any consumer that parses date-times from raw bytes breaks. Go code must use `events.Timestamp` for date-times in event data (A-06 found this end to end; the committed example does not show the escape).
- matching-network reads `DB_CONNECTION` in the same Npgsql form as the .NET services, plus a new optional `HTTP_PORT` (default 8085). A-09 can configure it like the others. `/api/matching/investors` answers 409 until the caller's founder profile has been projected, so seed scripts (A-10) should save profiles first and allow a second for the event.
- Go integration tests run when `FOUNDEROS_TEST_DATABASE_URL` and `FOUNDEROS_TEST_RABBITMQ_URL` are set; the CI `go` job sets both.
- **AI Advisor (A-07)**: the request body of `POST /api/ai/analyses` carries the product fields (name, tagline, description, category, targetMarket, goals, perspectives, optional productId), because ai-advisor does not read product_db; the web app (B-07) sends what it already has and polls `GET /api/ai/analyses/{id}` until `completed` or `failed`. `sync` mode answers **200** with the finished job instead of 202. `REDIS_URL` is required in `async-cache` and `full` (`.env.example` now sets `REDIS_URL=redis://localhost:6379`; A-09 sets `redis://redis:6379`). The cache key includes the provider chain (`ai:analysis:v1:{providers}:{sha256}`), and the cache is looked up once per job at creation, so `founderos_ai_cache_total` gives one hit or miss per job. A Redis outage counts as a miss and makes `/readyz` 503 but never fails a job. B-05 adds Gemini, the limiter, breaker, growth plans and `ai.analysis-completed.v1` (outbox plus a migration; RabbitMQ is not used yet). Open question for B-05: whether results from the `rules` fallback should be cached when `gemini` is first in the chain.
- Broker integration tests run only when `FOUNDEROS_TEST_RABBITMQ_URL` is set, so CI runs the unit tests only.
- **Containers (A-09).** `docker compose --profile apps up -d --build` runs everything; `deploy/compose-smoke.sh` checks it. Compose sets container addresses itself (`postgres`, `rabbitmq`, `redis`, `mailpit`, `identity-profile`, ...) and reads only shared values from `.env`. When a service starts reading a new variable (for example `CACHE_MODE` in C-01, `REDIS_URL` for product-feedback and matching-network), add it to that service's `environment` in `docker-compose.yml`, or it will not reach the container. New variable `WEB_API_BASE_URL` (build argument of the web image, default `http://localhost:8080`).
- **Cloud sessions and Docker:** run `deploy/cloud-env/docker-proxy.sh` once, then add `-f docker-compose.yml -f deploy/cloud-env/compose.proxy.yml` to the build/up command; build containers cannot reach NuGet, npm or the Go proxy without it (deploy/README.md). Start `dockerd` yourself if `docker info` fails (the script does).
- Known log noise in the containers, harmless for now: EF Core logs one `Failed executing DbCommand ... __EFMigrationsHistory` error on a fresh database (the table does not exist yet, then the migration creates it), and ASP.NET Core warns that Data Protection keys are kept inside the container (no service uses Data Protection; tokens are JWT).
- **Seed (A-10).** Keep `deploy/seed/seed-v1.json` small and readable (demo accounts for the viva). B-06 builds the separate generator for a few thousand synthetic records. When a feature adds data a demo needs (feedback in B-01, financials in B-02, connections in B-04), add it to the seed file and script and extend [demo.md](demo.md). Each seeded user costs one auth call (two on a re-run) against `RATE_LIMIT_AUTH_PER_MINUTE`.
- With a service stopped, the gateway answers `502` problem+json for its routes and recovers by itself when the service is back (checked in A-09). Retries, breaker and timeouts are C-03.

## Dates

The project author asked (2026-11-29) not to worry about submission dates. The plan was written on 2026-11-24 and coding starts on 2026-11-29, so the sprint dates in [plan.md](plan.md) are targets, not rules. Keep the backlog order. E1 to E4 and the report are never cut.

## Setup checklist (owner: project author)

- [x] Claude app shows the **Code** tab (plan includes cloud sessions)
- [x] Private GitHub repository `hrithikmudgil/founderos` created and connected to Claude Code
- [x] Stage 0 files pushed to `main`
- [ ] First CI run finished green (GitHub, Actions tab)
- [ ] Branch protection on `main` (pull request required, status check `ci-ok` required)
- [ ] Cloud environment **Default** edited and saved: setup script from `deploy/cloud-env/setup.sh`, three environment variables (see [workflow.md](workflow.md), step 6)
- [ ] First session started with the A-01 message

## Open questions (owner: project author)

| Question | Why it matters | Answer |
|---|---|---|
| Laptop for the viva demo (Docker, 8 GB RAM or more)? | Cloud VMs can run the stack, but the demo needs a machine | _open_ |
| Is the synopsis already submitted? | If not, update it to match the deviations in [product-brief.md](product-brief.md); if yes, list them in the final report | _open_ |
| .NET SDK version on the demo machine | CI and the cloud environment use .NET 10 (`DOTNET_VERSION` in `.github/workflows/ci.yml`, `deploy/cloud-env/setup.sh`) | _open_ |

Not needed any more: exact exam date and progress-report dates (the author said not to worry about them).

Answered: cloud sessions can reach NuGet, the Go module proxy, Docker Hub and Ubuntu apt under the default Trusted network access. The .NET SDK is not pre-installed; the setup script installs it.

## Done

- [x] Stage 0 skeleton, plan, backlog, ADRs
- [x] Cloud environment setup script tested on Ubuntu 24.04 (.NET SDK 10.0.115 installs in about 16 s and compiles C#)
- [x] Product brief and reference copy of the synopsis, so that every session starts with the full story
- [x] A-01 shared .NET library
- [x] A-03 API Gateway
- [x] A-02 Identity & Profile
- [x] A-04 Product & Feedback core
- [x] A-08 Web shell
- [x] A-05 Notification
- [x] A-06 Matching & Network skeleton
- [x] A-07 AI Advisor skeleton
- [x] A-09 Containers
- [ ] A-10 Seed v1 (pull request open; tick when merged)

## Decisions

See `docs/adr/`. Accepted: ADR-0001 monorepo and service boundaries, ADR-0002 Go for matching, ADR-0003 RabbitMQ over Kafka, ADR-0004 AI provider abstraction and fallback.
