# Plan: Tier 1 in about 19 days

Written 2026-11-24 (Tuesday). Coding started on 2026-11-29, so the dates below are targets, not rules (see [STATUS.md](STATUS.md)). The final submission must happen before the final exam, which is **before 2026-12-15**; the exact date is unknown. Keep the order of work. If time runs short, apply the cut order below.

## Principles

1. **Walking skeleton first.** By the end of Sprint A every service runs behind the gateway and one event flows end to end. Depth comes after integration works.
2. **Experiments are the M.Tech core.** E1 to E4 are never cut. Breadth is cut first.
3. **CI is the referee.** Cloud sessions may not be able to compile or run everything. A change is done when CI is green, not when it "looks right".
4. **Every behaviour under test is switchable by an environment variable**, so experiments need no code changes (see the toggles table).

## Schedule

| Sprint | Dates | Goal | Exit criteria |
|---|---|---|---|
| **A: Walking skeleton** | Tue Nov 24 to Sat Nov 28 | All six components run, behind the gateway, with one thin real feature each | Register, log in, fill profile, add a product through the UI and gateway. Registration produces a welcome notification and a Mailpit e-mail. Seeded investors are ranked. CI green. Tag **v0.1** (material for the end-of-November report) |
| **B: Depth** | Sun Nov 29 to Fri Dec 4 | Feedback, calculators, matching strategies, connections, AI pipeline, seed data | A second user rates a product. Calculators match hand-worked cases. A connection request produces an in-app alert and an e-mail. Ranked matches come with explanations. AI analysis returns from Gemini or the fallback. Tag **v0.2** |
| **C: Experiment substrate** | Sat Dec 5 to Tue Dec 8 | Cache modes, readiness score (two designs), resilience modes, metrics, Kubernetes smoke test | Every toggle works. Dashboards show metrics. **Code freeze Tue Dec 8** (tag v0.9) |
| **D: Evaluate and write** | Wed Dec 9 to Fri Dec 11 | k6 runs, graphs, final report, README, demo | Experiments E1 to E4 run 3 times each. Final report done. Tag **v1.0** on Fri Dec 11 |
| Buffer | Sat Dec 12 to Mon Dec 14 | Printing, binding, fixes | Nothing new is built |

Report drafting starts Dec 1 and runs alongside the sprints (chapters 1 to 5 as features land).

## Parallel work

Cloud sessions can run in parallel, one per branch. Order inside Sprint A:

1. **A-01 first, alone.** The shared .NET library is on the critical path.
2. After A-01 is merged: A-02, A-03, A-04, A-08 in parallel.
3. After A-01 is merged: A-05, A-06, A-07 in parallel with step 2.
4. A-09 and A-10 last.

Copy-paste prompts: [prompts.md](prompts.md).

## Scope

**In (Tier 1):** authentication and roles, profile, product submission with dropdown fields, perspective feedback, price calculators, AI analysis and growth plan, investor and founder matching, connection requests and notifications, readiness score, dashboard basics, Redis caching, events, resilience modes, metrics, Compose deployment, Kubernetes manifests with a CI smoke test, benchmarks, report.

**Already cut for time (move to "future work" in the report):**

- Tier 2 features: voting, collaboration hub, market tools, validation tracker, compliance checklist, community Q&A.
- Ollama provider. The chain is `gemini,rules`; the provider interface keeps Ollama pluggable.
- OpenTelemetry and Jaeger tracing. Metrics (Prometheus, Grafana) and structured logs with correlation ids stay.
- Elasticsearch. PostgreSQL search plus Redis is enough at this data size.
- Benchmarking on Kubernetes. Experiments run on Docker Compose. Kubernetes manifests are delivered and smoke-tested on kind in CI.

**Cut order if behind schedule** (first item goes first):

1. Grafana beyond one dashboard
2. Kubernetes smoke test in CI
3. E-mail delivery (keep in-app notifications)
4. Investor matching (keep founder matching, which is the USP)
5. Founder-facing dashboard polish

**Never cut:** E1 to E4 on at least one endpoint each, the final report, the walking skeleton.

## Experiments and toggles

| Experiment | Question | Toggle(s) | Configurations |
|---|---|---|---|
| **E1** Caching (RQ1) | Effect of caching on p95 latency, throughput and hit ratio | `CACHE_MODE` | `off`, `ttl`, `event` |
| **E2** Resilience (RQ2) | Availability and latency when a service is killed or degraded | `RESILIENCE_MODE` | `none`, `retry`, `breaker`, `full` |
| **E3** Readiness (RQ3) | API composition against event-driven read model | `READINESS_MODE` | `composition`, `readmodel`, each with and without a dependency down |
| **E4** AI pipeline (RQ4) | Queue, cache, limiter and fallback under a slow or failing provider | `AI_PROVIDER_CHAIN`, `AI_MOCK_LATENCY_MS`, `AI_MOCK_ERROR_RATE`, `AI_PIPELINE_MODE` | sync, async, async plus cache, async plus cache plus breaker plus fallback |

Protocol: warm-up 30 s, measured run 120 s, 3 runs per configuration, same machine for all configurations, hardware recorded in the results. The AI experiments use the mock provider only, never the real API.

## Deviations from the synopsis (state these in the final report)

- Ollama tier and OpenTelemetry/Jaeger deferred because of the shortened schedule.
- Benchmarks run on Docker Compose; Kubernetes is demonstrated by manifests and a kind smoke test.
- Multi-tenancy applies to private data (products, financials, feedback requests). Discovery data (public profiles) is an intentional cross-tenant, read-only projection. See ADR-0001.

## Risks

| Risk | Mitigation |
|---|---|
| .NET SDK is not pre-installed in cloud sessions | `deploy/cloud-env/setup.sh` installs .NET 10 (tested, about 16 s). Go, Node, Docker and Compose are pre-installed; Trusted network access already allows NuGet, the Go proxy, Docker Hub and Ubuntu apt. CI is the final referee |
| Integration surprises late | Walking skeleton in Sprint A; contracts committed first |
| Review overload from many parallel PRs | Small PRs, CI gate, squash-merge when CI is green and the acceptance check passes |
| Parallel sessions use up the shared plan usage limits | Two or three sessions at a time; finish open PRs before starting new ones |
| Sessions can push any branch (including `main`) and cannot push tags | Branch protection on `main` with `ci-ok` required; the project author creates tags on GitHub |
| No laptop for the demo or Docker runs | Cloud VMs have Docker (about 4 vCPUs, 16 GB RAM), so sessions can run the Compose stack; benchmarks run in a session or as a manual GitHub Actions workflow on shared hardware (state this limitation); a machine is still needed for the viva demo |
| Free-tier AI quota | Result cache, limiter, fallback chain; mock provider for all tests and benchmarks |
| Exam date earlier than Dec 14 | Apply the cut order and move Sprint D earlier |

## Definition of done (per backlog item)

- Works through the gateway (or, for UI items, through the UI).
- Unit tests for domain logic; CI green.
- Contracts updated if a route, event or environment variable changed.
- `docs/STATUS.md` updated.
- Verification steps written in the PR description.
