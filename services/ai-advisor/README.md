# ai-advisor (.NET), port 8083

Produces the AI product analysis and the growth action plan. Database `ai_db`, role `svc_ai`. Uses Redis for the result cache and job state. Design: [ADR-0004](../../docs/adr/0004-llm-provider-abstraction-and-fallback.md).

**Endpoints** (through the gateway under `/api/ai`):

| Method and path | Purpose |
|---|---|
| `POST /analyses` | accepts a product description, returns 202 and a job id |
| `GET /analyses/{id}` | job status and result (includes which provider answered) |
| `POST /growth-plans`, `GET /growth-plans/{id}` | same pattern for the growth action plan |

**Pipeline:** `IAnalysisProvider` with `GeminiProvider`, `RulesProvider`, `MockProvider`; background worker; Redis cache keyed by a hash of the normalised input; token-bucket limiter; retry with back-off on HTTP 429; circuit breaker that moves down the chain.

**Configuration:** `GEMINI_API_KEY`, `GEMINI_MODEL`, `AI_PROVIDER_CHAIN` (`gemini,rules`, `rules` or `mock`), `AI_PIPELINE_MODE` (`sync`, `async`, `async-cache`, `full`), `AI_MOCK_LATENCY_MS`, `AI_MOCK_ERROR_RATE`.

**Rules:** load tests use `mock` only, never the real API. Send only seeded or demo data to Gemini.

**Events published:** `ai.analysis-completed.v1`. **Backlog:** A-07 (skeleton), B-05 (Gemini, limiter, breaker), C-07 (fault toggles).
