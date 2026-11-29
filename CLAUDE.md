# FounderOS: instructions for Claude

M.Tech (CSE) project, UIET, Maharshi Dayanand University, Rohtak. A microservices platform for entrepreneurs: submit a product, get perspective-wise feedback (AI and real founders), get matched with investors and other founders, receive an AI growth action plan. The four experiments (E1 to E4 in docs/plan.md) are part of the grade, not an extra.

The product story and the decisions from the long planning chat are in **docs/product-brief.md**: read it right after this file. The full synopsis text is in docs/reference/synopsis.md (long; open only the section you need).

## Deadline and scope (read first)

- Final submission must happen **before the final exam, which is before 2026-12-15** (exact date unknown; the project author asked us not to worry about submission dates). The plan was written on 2026-11-24 and coding started on 2026-11-29, so the sprint dates in docs/plan.md are targets, not rules. Keep the backlog order. E1 to E4 and the report are never cut.
- Scope is **Tier 1 only** (docs/plan.md, docs/backlog.md). Do not start Tier 2: voting, collaboration hub, market tools, validation tracker, compliance checklist, community Q&A.
- Already cut for time, do not add: Ollama provider, OpenTelemetry/Jaeger, Elasticsearch, benchmarking on Kubernetes.
- Build a **walking skeleton first**. Every service runs behind the gateway and one event flows end to end before any service gets depth.

## Architecture

| Service | Stack | Port | Database (role) | Notes |
|---|---|---|---|---|
| gateway | .NET, YARP | 8080 | none | JWT validation, rate limiting, CORS, correlation id |
| identity-profile | .NET | 8081 | identity_db (svc_identity) | users, roles, profiles |
| product-feedback | .NET | 8082 | product_db (svc_product) | products, feedback, calculators, readiness score; Redis |
| ai-advisor | .NET | 8083 | ai_db (svc_ai) | async AI analysis and growth plan; Redis |
| notification | .NET | 8084 | notification_db (svc_notification) | in-app and e-mail (Mailpit in dev) |
| matching-network | **Go** | 8085 | matching_db (svc_matching) | investor and founder matching, connections; Redis |
| web | Vue 3, Vite, TypeScript, Pinia, Tailwind | 5173 | none | talks only to the gateway |

Infrastructure (Docker Compose): PostgreSQL 16 (5432), Redis 7 (6379), RabbitMQ 3 (5672, UI 15672), Mailpit (SMTP 1025, UI 8025). Observability profile later: Prometheus (9090), Grafana (3000).

Gateway routes (public API):

| Prefix | Service |
|---|---|
| `/api/identity/**` | identity-profile |
| `/api/products/**`, `/api/lookups/**`, `/api/calculators/**`, `/api/readiness/**` | product-feedback |
| `/api/ai/**` | ai-advisor |
| `/api/notifications/**` | notification |
| `/api/matching/**`, `/api/connections/**` | matching-network |

The gateway forwards the path unchanged: services map the full public path (for example `POST /api/identity/login`). Only `/api/identity/register|login|refresh`, `/healthz`, `/readyz` and `/metrics` are anonymous.

## Repo layout

```
services/<name>/        one folder per service (README.md says what it owns)
services/_shared/       shared .NET library (Founderos.Common)
web/                    Vue app
contracts/              event schemas and examples (OpenAPI is served by each service at /swagger)
deploy/                 compose helpers, Postgres init, k8s manifests
loadtest/               k6 scripts and run-all.sh
docs/                   product brief, plan, backlog, status, ADRs, results, report notes, reference/ (synopsis)
```

## Conventions (every service)

- **Config only through environment variables.** Names: `DB_CONNECTION`, `REDIS_URL`, `RABBITMQ_URL`, `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`, `SMTP_HOST`, `SMTP_PORT`, `GEMINI_API_KEY`, `GEMINI_MODEL`. Experiment toggles below. The gateway also reads its upstream URLs (`IDENTITY_URL`, `PRODUCT_URL`, `AI_URL`, `NOTIFICATION_URL`, `MATCHING_URL`), `CORS_ORIGINS`, `RATE_LIMIT_AUTH_PER_MINUTE` and `RATE_LIMIT_API_PER_MINUTE` (services/gateway/README.md). The web image takes `WEB_API_BASE_URL` (build argument, the gateway address the browser calls; deploy/README.md). Defaults for local dev live in `.env.example` only.
- **Experiment toggles** (every mode must switch by environment variable alone, and the active mode must appear in metrics): `CACHE_MODE=off|ttl|event`, `READINESS_MODE=composition|readmodel`, `RESILIENCE_MODE=none|retry|breaker|full`, `AI_PROVIDER_CHAIN=gemini,rules` (or `mock`, `rules`), `AI_PIPELINE_MODE=sync|async|async-cache|full`, `AI_MOCK_LATENCY_MS`, `AI_MOCK_ERROR_RATE`.
- **Errors:** RFC 7807 `application/problem+json`. Validation failures are HTTP 400 with an `errors` object.
- **Headers:** `X-Correlation-Id` (gateway creates it if missing; copy it into logs and event envelopes). `Idempotency-Key` on POST requests that create things.
- **Health and metrics:** `/healthz` (liveness), `/readyz` (readiness; checks database and broker), `/metrics` (Prometheus).
- **Logging:** structured JSON to stdout with the correlation id.
- **Auth:** JWT (HS256 with `JWT_SIGNING_KEY` in dev). Claims: `sub`, `role` (Founder, Investor, Mentor), `tid` (tenant id). Access token 15 minutes, refresh token 7 days. The gateway validates; services validate again (same issuer, audience, key).
- **Tenancy:** private data (products, financials, feedback requests, notifications) carries `tenant_id` and is filtered by it. Discovery data in matching-network (public profiles) is an intentional cross-tenant, read-only projection built from events. See ADR-0001.
- **Events:** RabbitMQ topic exchange `founderos.events`. Routing key equals the event type `<producer>.<name>.v<N>` (for example `identity.user-registered.v1`). Envelope: `contracts/events/envelope.schema.json`. Publish through a **transactional outbox**; consumers are **idempotent** (de-duplicate by event id); delivery is at-least-once. Event catalogue: `contracts/events/README.md`.
- **Database:** one database and one role per service (`deploy/postgres/init`). Migrations are committed. No service reads another service's database.
- **Tests:** unit tests for domain logic (calculators, scoring, providers). API smoke tests where cheap. CI must pass.

## Commands

```bash
cp .env.example .env && docker compose up -d      # infrastructure
docker compose --profile apps up -d --build       # services and web (after A-09)
dotnet build <solution> && dotnet test <solution> # one solution per .NET service under services/
(cd services/matching-network && go vet ./... && go test ./...)
(cd web && npm ci && npm run build)
```

## Cloud session notes

- The .NET 10 SDK comes from the environment's setup script (`deploy/cloud-env/setup.sh`). Go, Node 22, Docker with Compose, PostgreSQL 16 and Redis 7 are pre-installed. If `dotnet --version` fails, say so in the PR and let CI decide.
- Start infrastructure with `docker compose up -d`, not the pre-installed PostgreSQL or Redis services, so ports, roles and databases match the repo.
- Foreground commands wait 2 minutes by default (the environment raises this to 10). Start long jobs in the background and check health instead of blocking.
- Push branches only, never to `main`. Tags cannot be pushed from a session; the project author creates release tags on GitHub.
- The GitHub proxy rejects GraphQL, so `gh pr` and `gh issue` fail. Use the built-in GitHub tools or `gh api`.
- Full procedure for the project author: `docs/workflow.md`.

## Working agreements

1. At session start read this file, docs/product-brief.md, docs/plan.md, docs/backlog.md and docs/STATUS.md. Work only on the backlog IDs you were given.
2. **Never claim something runs or passes unless you ran it.** If your sandbox cannot compile or run something (no .NET SDK, no Go, no Docker, package registry blocked), say so in the PR description and let CI decide. Do not invent output.
3. Do not change a contract (route, event, environment variable name) without updating `contracts/` and docs, and flag it in the PR.
4. Small PRs, one backlog ID each where practical. Branch `feat/<id>-<slug>`, Conventional Commit messages, squash-merge when the `ci-ok` check is green. Update `docs/STATUS.md` in every PR.
5. No secrets in git. Do not send real user data to the Gemini API; use seeded or demo data.
6. If tooling blocks you for more than 30 minutes, simplify, leave a TODO in the PR, and move on. Do not expand scope to work around it.
7. A significant new decision gets a short ADR in `docs/adr/`.
