# Backlog (Tier 1)

IDs are used in branch names (`feat/a-02-identity-profile`) and PR titles. Tick items when merged to `main`. Dates and exit criteria: [plan.md](plan.md). Conventions: [../CLAUDE.md](../CLAUDE.md).

## Sprint A: Walking skeleton (Nov 24 to Nov 28) -> v0.1

- [ ] **A-01 Shared .NET library** (`services/_shared/Founderos.Common`). Problem+json middleware, correlation id, JSON logging, `/healthz` `/readyz` `/metrics`, JWT validation helper, config binding, event envelope types, transactional outbox (EF Core) with a RabbitMQ publisher, idempotent RabbitMQ consumer. Unit tests. **Run first; A-02 to A-07 depend on it.**
- [ ] **A-02 Identity & Profile.** Register, login, refresh, roles (Founder, Investor, Mentor), tenant id, profile get and update (founder: startup name, sector, stage, city, team size, bio, offers[], asks[]; investor: sectors[], stages[], ticket range, geographies[]). Publishes `identity.user-registered.v1` and `identity.profile-updated.v1` through the outbox. Migrations. Tests.
- [ ] **A-03 API Gateway (YARP).** Route table from CLAUDE.md, JWT validation, per-route rate limiting, CORS for `http://localhost:5173`, correlation id, fail-closed on invalid tokens.
- [ ] **A-04 Product & Feedback core.** Product CRUD (tenant-scoped), lookup lists (categories, target markets, business goals, perspectives), migrations, tests.
- [ ] **A-05 Notification.** Consume `identity.user-registered.v1`; create an in-app welcome notification and send an SMTP e-mail (Mailpit). `GET /api/notifications`, `PATCH /api/notifications/{id}/read`.
- [ ] **A-06 Matching & Network (Go) skeleton.** Config, health, metrics, Postgres with migrations, consume `identity.profile-updated.v1` into a projection table, `GET /api/matching/investors` ranked by a simple score. A Go messaging helper that mirrors the event envelope and de-duplicates by event id.
- [ ] **A-07 AI Advisor skeleton.** `IAnalysisProvider`, `RulesProvider`, `MockProvider`; `POST /api/ai/analyses` returns 202 with a job id; `GET /api/ai/analyses/{id}`; background worker; Redis result cache keyed by a hash of the normalised input.
- [ ] **A-08 Web shell** (Vue 3, Vite, TypeScript, Pinia, Vue Router, Tailwind). Login and register, profile, add product (dropdown fields for category, target market, goals), notifications list. API client with token refresh. Talks only to the gateway.
- [ ] **A-09 Containers.** Dockerfile per service and for the web app, Compose profile `apps`, CI builds the images.
- [ ] **A-10 Seed script v1.** Demo founders and investors through the API; short demo script in `docs/demo.md`.

## Sprint B: Depth (Nov 29 to Dec 4) -> v0.2

- [ ] **B-01 Perspectives and feedback.** Feedback requests per product. Structured feedback: a 1 to 5 rating for each selected perspective (design, technical, price, sustainability, investor), one suggested change, optional comment. Product updates and reactions (basic). Event `feedback.added.v1`.
- [ ] **B-02 Price calculators.** Runway, burn rate, break-even, unit economics (CAC, LTV, LTV:CAC). Pure functions with unit tests of hand-worked cases. Financial snapshot stored per product. Event `product.financials-updated.v1`.
- [ ] **B-03 Matching strategies.** Investor strategy and founder Offers/Asks strategy (formulas in `services/matching-network/README.md`), explanation per factor, discovery filters (sector, stage, city), weights from configuration. Tests.
- [ ] **B-04 Connection requests.** Send, accept, reject. Events `network.connection-requested.v1` and `network.connection-accepted.v1`. Notification consumes them (in-app and e-mail).
- [ ] **B-05 AI providers.** `GeminiProvider` (free tier, key from `GEMINI_API_KEY`), provider chain, token-bucket limiter, retry with exponential back-off on HTTP 429, circuit breaker, metrics for tier share and cache hits. Analysis and growth-plan prompts with schema-checked JSON output. Rule-based fallback content. Event `ai.analysis-completed.v1`.
- [ ] **B-06 Seed generator.** Deterministic generator of a few thousand synthetic investors, founders and products. Documented, loadable in one command.
- [ ] **B-07 Web depth.** Feedback screens, calculators, matches with explanations, connection requests, AI analysis and growth plan (poll the job), notification bell.
- [ ] **B-08 Contracts.** OpenAPI per service at `/swagger`. A committed JSON Schema and example for every event. CI validates the examples against the schemas.

## Sprint C: Experiment substrate (Dec 5 to Dec 8) -> code freeze, v0.9

- [ ] **C-01 Cache modes.** `CACHE_MODE=off|ttl|event` for matching and price endpoints. Event-driven invalidation. Hit and miss metrics.
- [ ] **C-02 Readiness score.** `READINESS_MODE=composition|readmodel`. Same score either way. Gaps list. Read model built from events, result cached in Redis. Weights 20/30/30/20 (profile, financial, validation and traction, peer feedback).
- [ ] **C-03 Resilience modes.** `RESILIENCE_MODE=none|retry|breaker|full` on gateway-to-service and service-to-service calls (Polly), rate limiting, idempotency keys.
- [ ] **C-04 Metrics.** Prometheus scrape endpoints everywhere. Compose profile `observability` with Prometheus and Grafana. One dashboard: p50/p95/p99 latency, requests per second, errors, cache hit ratio, AI tier share.
- [ ] **C-05 Kubernetes.** Manifests in `deploy/k8s` for kind. CI job "kind smoke": apply, wait for ready, call `/healthz` through the gateway.
- [ ] **C-06 Security basics.** Input validation, security headers, rate limiting on auth endpoints, secrets only from environment or Kubernetes Secrets, dependency audit step in CI (informational).
- [ ] **C-07 Failure injection.** Scripts to stop and start a service container; fault toggles for the mock AI provider.

## Sprint D: Evaluate and write (Dec 9 to Dec 11) -> v1.0

- [ ] **D-01 k6 scripts** for E1 to E4 and `loadtest/run-all.sh` that runs every configuration 3 times and writes CSV and JSON to `loadtest/out/`.
- [ ] **D-02 Run the experiments.** On a laptop, or with the manual GitHub Actions workflow `benchmarks`. Same machine for all configurations. Record hardware.
- [ ] **D-03 Graphs and tables** from the results (matplotlib script) into `docs/results/`.
- [ ] **D-04 Final report, README, demo.** Department report format, results, limitations, deviations from the synopsis, README with a ten-minute set-up, complete ADR set, demo script. Tag `v1.0`.

## Standing item

- [ ] **R-01 Report drafting** (from Dec 1). Chapters 1 to 5 as features land; keep `docs/report/` notes next to the code.
