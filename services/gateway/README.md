# gateway (.NET, YARP), port 8080

Single entry point for the web app. No database.

**Responsibilities:** route `/api/*` to services (table in `CLAUDE.md`), validate the JWT and fail closed, rate limiting per route (stricter on auth endpoints), CORS for `http://localhost:5173`, create or propagate `X-Correlation-Id`, `/healthz`.

**Configuration (environment):** `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`, upstream URLs (`IDENTITY_URL`, `PRODUCT_URL`, `AI_URL`, `NOTIFICATION_URL`, `MATCHING_URL`), `RESILIENCE_MODE`.

**Backlog:** A-03 (routes, auth, rate limit, CORS), C-03 (resilience modes), C-06 (security basics).

**Resilience modes (C-03):** `none` forwards directly; `retry` adds timeouts and retries with back-off; `breaker` adds a circuit breaker; `full` adds rate limiting and idempotency-key handling.
