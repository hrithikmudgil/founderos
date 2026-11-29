# ai-advisor (.NET), port 8083

Produces the AI product analysis and (from B-05) the growth action plan. Database `ai_db`, role `svc_ai`. Uses Redis for the result cache. Design: [ADR-0004](../../docs/adr/0004-llm-provider-abstraction-and-fallback.md).

```
services/ai-advisor/
  AiAdvisor.slnx
  src/AiAdvisor.Api/        minimal API (Program.cs, AiOptions.cs, Domain/, Providers/, Caching/, Jobs/, Endpoints/, Data/ with Migrations/)
  tests/AiAdvisor.Tests/    xUnit: normalisation and hash, rules and mock providers, provider chain, options, Redis URL, API (in-memory host, SQLite, in-memory cache)
```

Uses `services/_shared/Founderos.Common` for problem+json, correlation id, JSON logs, JWT, health, metrics and the mode gauge.

## Status by backlog item

| Item | What | State |
|---|---|---|
| A-07 | `IAnalysisProvider`, `RulesProvider`, `MockProvider`, provider chain with plain fallback, `POST`/`GET /api/ai/analyses`, background worker, Redis result cache, `AI_PIPELINE_MODE` | done |
| B-05 | `GeminiProvider`, token-bucket limiter, retry on HTTP 429, circuit breaker, growth plans (`POST`/`GET /api/ai/growth-plans`), event `ai.analysis-completed.v1` (outbox), tier-share metrics | to do |
| C-07 | fault toggles and scripts for E4 | to do |

## Endpoints

Through the gateway, which forwards the path unchanged. Every route needs a token. Jobs are private data: filtered by `tid`, another tenant's job is a 404.

| Method and path | Purpose | Responses |
|---|---|---|
| `POST /api/ai/analyses` | create an analysis job (founders only); honours `Idempotency-Key` | **202** + job (async modes) or **200** + finished job (`sync` mode), `Location: /api/ai/analyses/{id}`; 400, 403, 422 (key reused with another body) |
| `GET /api/ai/analyses/{id}` | job status and result, including which provider answered | 200, 404 |

Request (`category`, `targetMarket`, `goals` are codes from `/api/lookups`; unknown codes are accepted; `perspectives` must be Tier 1 codes and defaults to all five):

```json
{
  "productId": "0195f3c2-...",
  "name": "KrishiLink",
  "tagline": "Fair prices for small farmers",
  "description": "A marketplace that connects 1200 farmers with local buyers.",
  "category": "agritech",
  "targetMarket": "rural",
  "goals": ["raise-funding"],
  "perspectives": ["design", "price", "investor"]
}
```

`productId` (optional) only links the job to a product; it is not checked against product-feedback. Limits: `name` 1 to 120 characters, `tagline` up to 160, `description` 20 to 4000, at most 10 goals.

Job:

```json
{
  "id": "019ad0c4-...",
  "status": "completed",
  "productId": "0195f3c2-...",
  "provider": "rules",
  "cached": false,
  "createdAt": "2026-11-29T10:00:00+00:00",
  "completedAt": "2026-11-29T10:00:00.12+00:00",
  "result": {
    "summary": "KrishiLink is a product in AgriTech for rural markets. ...",
    "marketSummary": "Rural markets need low prices, local languages, ...",
    "perspectives": [
      { "perspective": "design", "suggestedChanges": ["..."], "techniques": ["..."] }
    ]
  },
  "error": null
}
```

`status`: `queued`, `running`, `completed`, `failed` (then `error` says why and `result` is null). Clients poll `GET` until `completed` or `failed`; B-05 adds the completion event and notification.

## Pipeline

1. `POST` validates and **normalises** the input (whitespace collapsed, codes lower-case, goals sorted, perspectives de-duplicated in display order) and hashes it (SHA-256).
2. With the cache on, `POST` looks the hash up once: a hit completes the job at once (`cached: true`, no provider call). Otherwise the job is stored as `queued` and the worker is woken. The worker does not look again, so each job counts exactly one hit or miss.
3. **`AnalysisWorker`** (background service) picks queued jobs oldest first, up to 4 at a time. It claims a job with a conditional update (`queued` to `running`), so a job never runs twice at once. Jobs live in PostgreSQL and survive a restart; a job left `running` for more than 5 minutes is queued again, and fails after 3 attempts.
4. **`ProviderChain`** tries the providers of `AI_PROVIDER_CHAIN` in order; a provider that throws is counted and the next one is tried. If all fail, the job is `failed`.
5. The answer is written to Redis under `ai:analysis:v1:{providers}:{sha256}` for 24 hours. The provider list is part of the key, so changing the chain between experiment runs never serves another chain's results. A Redis error counts as a miss and never fails a job.

| Provider | Behaviour |
|---|---|
| `rules` | Deterministic templates chosen from category, target market, goals and text signals (no tagline, no numbers, short description). No network, no key. Always the safe last tier |
| `mock` | Waits `AI_MOCK_LATENCY_MS`, fails with probability `AI_MOCK_ERROR_RATE`, else returns a short fixed analysis. For tests and benchmarks |
| `gemini` | Accepted in the chain but **skipped with a start-up warning until B-05**. A chain with only `gemini` stops start-up |

`AI_PIPELINE_MODE` (experiment E4):

| Mode | Behaviour |
|---|---|
| `sync` | `POST` runs the chain inside the request and answers 200 with the finished job. No cache |
| `async` | 202 and a job; the worker runs it. No cache |
| `async-cache` | `async` plus the Redis result cache |
| `full` (default) | Same as `async-cache` in A-07; B-05 adds the limiter and circuit breaker |

## Metrics

On `/metrics`, next to the shared HTTP metrics:

| Metric | Labels |
|---|---|
| `founderos_mode` | `toggle="AI_PIPELINE_MODE"` and `toggle="AI_PROVIDER_CHAIN"` (configured chain), `mode` |
| `founderos_ai_jobs_total` | `result`: `completed`, `failed` |
| `founderos_ai_provider_calls_total` | `provider`, `result`: `success`, `failure` |
| `founderos_ai_provider_duration_seconds` | `provider` (successful calls) |
| `founderos_ai_cache_total` | `result`: `hit`, `miss`, `error` |
| `founderos_ai_job_duration_seconds` | `mode` (creation to completion) |

## Configuration

Environment variables only: `DB_CONNECTION` (required), `REDIS_URL` (required in `async-cache` and `full`; `redis://[user:password@]host[:port][/db]` or a StackExchange.Redis string such as `localhost:6379`), `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`, `AI_PIPELINE_MODE` (default `full`), `AI_PROVIDER_CHAIN` (default `rules`), `AI_MOCK_LATENCY_MS` (0 to 120000, default 0), `AI_MOCK_ERROR_RATE` (0 to 1, default 0). `GEMINI_API_KEY` and `GEMINI_MODEL` are read from B-05. `RABBITMQ_URL` is not used yet (B-05 publishes the completion event). Invalid values stop start-up with one message naming each.

Port: `ASPNETCORE_HTTP_PORTS=8083` (the launch profile uses 8083 too). Migrations are applied at start-up (retried for about a minute while PostgreSQL starts). `/readyz` checks the database and, when the cache is on, Redis.

**Rules:** load tests use `mock` only, never the real API. Send only seeded or demo data to Gemini.

## Run locally

```bash
docker compose up -d postgres redis      # from the repository root, after cp .env.example .env
cd services/ai-advisor
set -a; . ../../.env; set +a
export DB_CONNECTION="Host=localhost;Port=5432;Database=ai_db;Username=svc_ai;Password=svc_ai_dev"
dotnet run --project src/AiAdvisor.Api
```

With `AI_PROVIDER_CHAIN=gemini,rules` from `.env.example`, the start-up log warns that `gemini` is skipped and the rules provider answers.

## Tests

```bash
dotnet test services/ai-advisor/AiAdvisor.slnx
```

The API tests run the service in memory on SQLite with an in-memory result cache and call one worker pass directly.
