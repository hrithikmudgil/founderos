# Status

Last updated: 2026-11-29

## Now

**A-01 (shared .NET library), A-02 (Identity & Profile), A-03 (API Gateway) and A-04 (Product & Feedback core) are merged.** A-05 to A-08 run in parallel ([plan.md](plan.md)). Shared library usage: [services/_shared/README.md](../services/_shared/README.md); gateway: [services/gateway/README.md](../services/gateway/README.md).

**A-02 (Identity & Profile)** (merged): register, login, refresh with rotation and reuse detection, `GET /me`, `GET`/`PUT /profile` for founders, investors and mentors, a tenant per account, profile completeness, EF Core migration, and `identity.user-registered.v1` / `identity.profile-updated.v1` through the outbox. Details: [services/identity-profile/README.md](../services/identity-profile/README.md).

**A-04 (Product & Feedback core)** (merged): tenant-scoped product CRUD under `/api/products` (founders create; other tenants get 404), `Idempotency-Key` on `POST /api/products`, the dropdown lists under `/api/lookups`, EF Core migration, and `product.created.v1` through the outbox. Details: [services/product-feedback/README.md](../services/product-feedback/README.md).

**A-05 (Notification) is in review** on branch `feat/a-05-notification`: consumes `identity.user-registered.v1` (queue `notification`, idempotent by event id plus a unique `(source_event_id, user_id)` index) and creates a welcome notification with a next step for the role, plus a welcome e-mail through an e-mail outbox table (`email_messages`) that a background sender delivers over SMTP with retries and back-off (Mailpit in dev). `GET /api/notifications[?unread=true&limit=]` and `PATCH /api/notifications/{id}/read` (204, 404 for others' ids), filtered by tenant and user. EF Core migration, 39 tests, and a manual end-to-end run (register through the gateway, notification listed, e-mail in Mailpit, e-mail retried while Mailpit was stopped). Details: [services/notification/README.md](../services/notification/README.md).

**A-08 (Web shell) is in review** on branch `feat/a-08-web-shell`: Vue 3 + Vite + TypeScript + Pinia + Vue Router + Tailwind 4. Landing, register, login, profile (founder and investor sections, completeness), add product with lookup dropdowns, my products, notifications with an unread badge. API client with in-memory tokens, one shared in-flight refresh, problem+json field errors and `Idempotency-Key` on product create. 25 vitest tests. Details: [web/README.md](../web/README.md).

**A-06 (Matching & Network skeleton, Go) is in review** on branch `feat/a-06-matching-skeleton`: Go 1.24 service on port 8085 with chi, pgx and amqp091-go. Consumes `identity.profile-updated.v1` into a cross-tenant `profiles` projection (newest `updatedAt` wins), de-duplicating by event id in `processed_events` (same table, queue topology and requeue-once/dead-letter rules as the .NET consumer). `GET /api/matching/investors` ranks investors for the calling founder with a simple fixed score (sector 0.5, stage 0.3, geography 0.2) and per-factor explanation. JWT, correlation id, problem+json, `/healthz` `/readyz` `/metrics`, embedded SQL migrations. Unit tests plus integration tests against PostgreSQL and RabbitMQ (CI runs both as service containers). Verified end to end through the gateway with identity-profile. Details: [services/matching-network/README.md](../services/matching-network/README.md).

**A-07 (AI Advisor skeleton) is in review** on branch `feat/a-07-ai-advisor-skeleton`: `IAnalysisProvider` with `RulesProvider` (deterministic templates) and `MockProvider` (`AI_MOCK_LATENCY_MS`, `AI_MOCK_ERROR_RATE`), a provider chain with plain fallback (`AI_PROVIDER_CHAIN`; `gemini` is accepted but skipped until B-05), `POST /api/ai/analyses` (202 and a job id, founders only, `Idempotency-Key`) and `GET /api/ai/analyses/{id}` (tenant-scoped), jobs in PostgreSQL run by a background worker (conditional claim, lease recovery), and a Redis result cache keyed by the SHA-256 of the normalised input. `AI_PIPELINE_MODE` `sync|async|async-cache|full` switches inline processing and the cache; mode and chain are on `/metrics`. EF Core migration, 42 tests, and a manual end-to-end run through the gateway with identity-profile, PostgreSQL and Redis. Details: [services/ai-advisor/README.md](../services/ai-advisor/README.md).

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
- [ ] A-08 Web shell (pull request open; tick when merged)
- [ ] A-05 Notification (pull request open; tick when merged)
- [ ] A-06 Matching & Network skeleton (pull request open; tick when merged)
- [ ] A-07 AI Advisor skeleton (pull request open; tick when merged)

## Decisions

See `docs/adr/`. Accepted: ADR-0001 monorepo and service boundaries, ADR-0002 Go for matching, ADR-0003 RabbitMQ over Kafka, ADR-0004 AI provider abstraction and fallback.
