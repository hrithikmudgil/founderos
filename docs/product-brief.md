# Product brief

Read this right after `CLAUDE.md`. It carries the product story and the decisions from the long planning chat with the project author, so a session builds what was agreed. If this file disagrees with `CLAUDE.md`, `docs/plan.md` or an ADR, those win: they record later decisions. The full synopsis is in [reference/synopsis.md](reference/synopsis.md). It is long, so open only the section you need (for example "Matching and Network Engine", "AI Advisor" or "Evaluation Design").

## What FounderOS is

A website where an entrepreneur adds a product, chooses the perspectives it should be judged from, gets feedback from AI and from real entrepreneurs, is matched with investors and other founders, and ends with an AI growth action plan and an Investor Readiness Score.

It is also an M.Tech (CSE) project about production-grade distributed systems. Every hard problem (caching, partial failure, data owned by several services, a slow and quota-limited AI service) becomes a measurable experiment (E1 to E4 in [plan.md](plan.md)). The experiments and the written report are graded. The user interface is deliberately minimal.

## Why not just use a chatbot (the USP)

AI-powered intelligence + real entrepreneurial experience + meaningful business connections.

A chatbot gives suggestions. FounderOS also connects the founder with real people who can help: honest feedback on a product, experienced founders, possible co-founders and partners, investors. Matching quality and the connection workflow are therefore core features, not extras.

## Roles

| Role | What they do |
|---|---|
| Founder | Fills a profile with Offers and Asks, adds products, requests feedback, gets matches, an AI plan and a readiness score |
| Investor | Fills a profile (sectors, stages, ticket range, geographies), appears in investor matching, can give feedback |
| Mentor | Can give structured feedback. Mentor booking and reviews are future work |

## The 13-step journey and where each step lives

This is the author's original sketch of the website. The web app shows it as a wizard.

| # | Step | Lives in |
|---|---|---|
| 1 | Landing page | web |
| 2 | Login / sign up | identity-profile |
| 3 | Entrepreneur profile | identity-profile |
| 4 | Add your product | product-feedback |
| 5 to 7 | Product category, target market, business goals | dropdown fields of step 4 (`/api/lookups`), not separate features |
| 8 | AI product analysis | ai-advisor (asynchronous job) |
| 9 | Select perspectives | product-feedback (feedback requests) |
| 10 | Match with entrepreneurs | matching-network |
| 11 | Receive feedback | product-feedback; notification tells the founder |
| 12 | AI growth action plan | ai-advisor |
| 13 | Personal dashboard | web: readiness score, matches, notifications, plan, calculators |

## Perspectives

The platform shows a founder how the startup looks from another person's chair.

| Perspective | Question it answers | Feature | Tier |
|---|---|---|---|
| Design | Is it usable and appealing? | Peer ratings and suggestions, AI critique | 1 |
| Technical | Is it feasible and scalable? | Peer and AI review | 1 |
| Price / financial | Will the finances survive? | Runway, burn rate, break-even, unit economics (CAC, LTV, LTV:CAC) calculators | 1 |
| Sustainability | Is it viable long term? | Structured review checklist, AI comments | 1 |
| Investor | Would an investor fund me today? | Investor Readiness Score with a list of gaps | 1 |
| Customer | Does anyone want this? | Validation tracker (interviews, surveys, waitlist, NPS-style score) | 2 |
| Market and competitor | How big is the market, who else is in it? | AI market summary, TAM/SAM/SOM calculator, competitor tracker | 2 |
| Regulatory | What am I legally missing? | Compliance checklist by business type (India: incorporation, GST, trademark, DPIIT / Startup India) | 2 |
| Mentor | What would an expert fix first? | Structured mentor review | future |

Feedback is a structured form: a 1 to 5 rating for each selected perspective, one suggested change, and an optional comment. Founders can also post product updates and collect appraisals, reactions and comments on them. The AI analysis adds suggested changes, betterment techniques and a market-analysis summary for each perspective.

## Scope tiers

- **Tier 1 (build this, see [backlog.md](backlog.md)):** authentication and roles, profile, product submission with dropdown fields, perspective feedback, price calculators, AI analysis and growth plan, investor and founder matching with discovery filters (sector, stage, city), connection requests with notifications, readiness score and dashboard, Redis caching, events, resilience modes, metrics, Compose deployment, Kubernetes manifests with a CI smoke test, benchmarks, report.
- **Tier 2 (do not build now):** product voting (Redis sorted sets), collaboration hub and partnership opportunities (the same Offers/Asks model with manufacture, market and distribute categories), market tools (TAM/SAM/SOM, competitor tracker), customer validation tracker, compliance checklist, community Q&A board.
- **Tier 3 (future work, documented only):** real-time chat, mentor booking and reviews, full community and mentorship programmes, AI-generated pitch feedback.

## What the project must prove

Five objectives: a polyglot microservices platform with perspective-wise feedback; a matching and networking engine with ranked, explainable matches and event-driven notifications; AI analysis and a growth plan behind a provider abstraction with queue, cache, rate limit and fallback; an Investor Readiness Score plus Redis caching compared experimentally; production-grade engineering (database per service, containers, Kubernetes manifests, CI, observability, security basics, failure injection, ADRs, a ten-minute README).

Four research questions, each answered by one experiment (toggles and protocol in [plan.md](plan.md)):

| Question | Experiment |
|---|---|
| RQ1 Caching: how much do cache-aside and event-driven invalidation improve p95 latency, throughput and hit ratio? | E1 |
| RQ2 Resilience: how do timeouts, retries, circuit breakers, rate limits and idempotency keys affect availability and latency when a service is killed or slow? | E2 |
| RQ3 Composition versus events: API composition against an event-driven read model for the readiness score, with a dependency down | E3 |
| RQ4 AI dependency: queue, result cache, rate limit and circuit breaker with a rule-based fallback when the provider is slow or down | E4 |

## Boundaries to respect

- A prototype. Benchmarks show the relative behaviour of design alternatives, not production capacity.
- AI uses a free-tier model with small quotas. All load and failure tests use the mock provider. Only synthetic or demo data goes to the real provider, because free-tier prompts may be used by the provider to improve its products.
- Matching and scoring are transparent weighted rules on seeded data (a few thousand synthetic investor and founder records). No machine-learning model is trained.
- One Go service only (matching-network). Everything else on the server side is .NET.
- Keep the frontend small. Effort goes into backend architecture, evaluation and deployment.
- Compliance content is informational, not legal or financial advice.

## Deviations from the synopsis (decided after it was written)

- The Ollama tier is deferred. The provider chain is `gemini,rules`; the interface keeps Ollama pluggable.
- OpenTelemetry and Jaeger are deferred. Prometheus metrics and JSON logs with correlation ids stay.
- Elasticsearch is not used. PostgreSQL search plus Redis is enough at this data size.
- Benchmarks run on Docker Compose. Kubernetes is delivered as manifests with a kind smoke test in CI, not as the benchmark platform.
- Multi-tenancy applies to private data (products, financials, feedback requests, notifications). Public discovery profiles are an intentional cross-tenant, read-only projection ([ADR-0001](adr/0001-monorepo-and-service-boundaries.md)).
- All Tier 2 features are future work.
