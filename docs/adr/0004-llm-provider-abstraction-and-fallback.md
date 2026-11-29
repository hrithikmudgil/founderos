# ADR-0004: AI provider abstraction, asynchronous jobs and a fallback chain

- Status: Accepted
- Date: 2026-11-24

## Context

The AI features (product analysis, growth action plan) use a free-tier hosted model. Free-tier quotas are small and can change, latency is high and variable, and the provider may be slow or unavailable. Prompts sent on the free tier may be used by the provider to improve its products. The AI pipeline is also research question RQ4.

## Decision

- All model access sits behind one interface, `IAnalysisProvider`.
- Providers: **Gemini** (free tier, Flash-class model, primary), **rules** (template engine, always available), **mock** (configurable latency and error rate, used for all tests and benchmarks). The chain is set by `AI_PROVIDER_CHAIN`, for example `gemini,rules`. An Ollama provider was considered and deferred for time.
- **Asynchronous jobs**: `POST` returns 202 with a job id; a background worker calls the provider; the client polls, and completion raises an event and an in-app notification.
- **Result cache** in Redis keyed by a hash of the normalised input, so repeated submissions use no quota.
- **Quota protection**: token-bucket limiter below the provider's per-minute limit, retry with exponential back-off on HTTP 429.
- **Circuit breaker**: after repeated failures or timeouts the worker moves to the next provider and probes the failed one later.
- **Pipeline modes** for E4 (`AI_PIPELINE_MODE`): `sync`, `async`, `async-cache`, `full`.
- **Data protection**: only seeded or demo data goes to the real provider.

## Consequences

- AI features keep working when the provider is slow, rate-limited or down, at the cost of simpler rule-based output.
- Load tests never touch the real API, so they cannot burn the quota.
- The quality of rule-based output is lower; the UI shows which provider produced a result.

## Alternatives considered

- **Synchronous calls straight to the provider**: simplest, but blocks requests and fails whenever the provider does.
- **Several hosted providers**: more keys and quotas to manage, little extra value for the evaluation.
- **Local model as secondary tier (Ollama)**: attractive, but needs extra containers and time; deferred.
