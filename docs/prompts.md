# Copy-paste prompts for cloud sessions

Start one cloud session per backlog item, on this repository. Each session works on its own branch and opens a pull request. Order for Sprint A is in [plan.md](plan.md): **A-01 first and alone**, merge it, then the others in parallel.

## Template

```
Read CLAUDE.md, docs/product-brief.md, docs/plan.md, docs/backlog.md and docs/STATUS.md first.

Task: implement backlog item <ID> only (<short title>).
Create branch feat/<id>-<slug> from main.

Follow the conventions in CLAUDE.md (routes, environment variables, events, problem+json).
Add tests. Run what your sandbox can run. If you cannot compile or run something here,
say so in the PR description and let CI decide. Do not invent output.
Update docs/STATUS.md. Open a pull request titled "<ID>: <title>" whose description says
how to verify it, step by step.
```

## Sprint A prompts

**A-01 (run first, alone)**

```
Read CLAUDE.md, docs/product-brief.md, docs/plan.md, docs/backlog.md and docs/STATUS.md first.

Task: implement backlog item A-01 only (shared .NET library).
Create branch feat/a-01-shared-library from main.
Create services/_shared/Founderos.Common (target net10.0) and a test project.
Include problem+json middleware, correlation-id middleware, JSON logging,
/healthz /readyz /metrics helpers, JWT validation setup, event envelope types that match
contracts/events/envelope.schema.json, a transactional outbox (EF Core) with a RabbitMQ
publisher, and an idempotent RabbitMQ consumer. Keep the public API small and documented.
Add unit tests. Run dotnet build and dotnet test if you can; otherwise say so in the PR and
let CI decide. Update docs/STATUS.md. Open a PR titled "A-01: shared .NET library".
```

**A-02 Identity & Profile, A-03 Gateway, A-04 Product core, A-08 Web shell** (after A-01 is merged; run in parallel)

```
Read CLAUDE.md, docs/product-brief.md, docs/plan.md, docs/backlog.md and docs/STATUS.md first.

Task: implement backlog item A-02 only (Identity & Profile).
Create branch feat/a-02-identity-profile from main.
Use services/_shared/Founderos.Common. Read services/identity-profile/README.md for the
endpoints and events. Add EF Core migrations and tests. Run what you can; otherwise say so
in the PR and let CI decide. Update docs/STATUS.md. Open a PR titled
"A-02: Identity & Profile service" with step-by-step verification.
```

Change the ID, slug, title and service README for A-03 (`services/gateway`), A-04 (`services/product-feedback`) and A-08 (`web`).

**A-05 Notification, A-06 Matching skeleton (Go), A-07 AI Advisor skeleton** (after A-01 is merged)

Same template. For A-06 add: "The Go service must read and write the same event envelope as the .NET services (contracts/events). It de-duplicates events by id."

**A-09 Containers, A-10 Seed script** (after A-02 to A-08 are merged)

Same template. For A-09 add: "`docker compose --profile apps up -d --build` must start every service and the web app, all healthy."

## Later sprints

Use the template with the IDs from [backlog.md](backlog.md). For Sprint C items add: "The mode must be switchable by the environment variable named in CLAUDE.md with no code change, and the active mode must appear in /metrics."
