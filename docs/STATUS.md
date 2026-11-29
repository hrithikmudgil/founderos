# Status

Last updated: 2026-11-29

## Now

**A-01 (shared .NET library) is merged.** A-02 to A-08 run in parallel ([plan.md](plan.md)).

**A-03 (API Gateway, YARP) is in review** on branch `feat/a-03-gateway`: `services/gateway` with the route table from `CLAUDE.md`, JWT validation that fails closed (also on the anonymous auth routes), per-route rate limits (`auth` per IP, `api` per user) with 429 problem+json and a rejection counter, CORS for the web app, correlation id forwarding, problem+json for 401/404/429/502. 47 tests (real YARP forwarding to an echo server). Usage: [services/gateway/README.md](../services/gateway/README.md).

Notes for the next sessions:

- **The gateway forwards paths unchanged.** Services map the full public path, for example `POST /api/identity/login`, `GET /api/notifications` (A-02, A-04 to A-07).
- Only `/api/identity/register`, `/login`, `/refresh` are anonymous. Everything else needs a token, including `/api/lookups/**`.
- New gateway variables: `IDENTITY_URL`, `PRODUCT_URL`, `AI_URL`, `NOTIFICATION_URL`, `MATCHING_URL` (required), `CORS_ORIGINS`, `RATE_LIMIT_AUTH_PER_MINUTE`, `RATE_LIMIT_API_PER_MINUTE` (optional). Load tests (D-01) must raise `RATE_LIMIT_API_PER_MINUTE` or spread requests over many users.
- Producers call `modelBuilder.AddOutbox()`, consumers `modelBuilder.AddInbox()`, then create their own migration; the tables live in each service's database.
- Experiment toggles are read with `configuration.GetMode(...)`, which also puts the active mode on `/metrics` (`founderos_mode`).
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
- [ ] A-03 API Gateway (pull request open; tick when merged)

## Decisions

See `docs/adr/`. Accepted: ADR-0001 monorepo and service boundaries, ADR-0002 Go for matching, ADR-0003 RabbitMQ over Kafka, ADR-0004 AI provider abstraction and fallback.
