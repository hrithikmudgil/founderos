# Status

Last updated: 2026-11-29

## Now

Stage 0 is in the repository: product brief, plan, backlog, ADRs, CI, infrastructure Compose file, cloud setup script, workflow guide. Next: finish the setup checklist below, then start **A-01** (shared .NET library). See [plan.md](plan.md) and [workflow.md](workflow.md).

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

## Decisions

See `docs/adr/`. Accepted: ADR-0001 monorepo and service boundaries, ADR-0002 Go for matching, ADR-0003 RabbitMQ over Kafka, ADR-0004 AI provider abstraction and fallback.
