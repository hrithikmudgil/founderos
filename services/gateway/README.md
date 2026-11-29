# gateway (.NET, YARP), port 8080

Single entry point for the web app. No database.

**Responsibilities:** route `/api/*` to services (table in `CLAUDE.md`), validate the JWT and fail closed, rate limiting per route (stricter on auth endpoints), CORS for `http://localhost:5173`, create or propagate `X-Correlation-Id`, `/healthz`.

**Backlog:** A-03 (routes, auth, rate limit, CORS), C-03 (resilience modes), C-06 (security basics).

```
services/gateway/
  Founderos.Gateway.slnx
  src/Founderos.Gateway/          GatewayHost (pipeline), GatewayRoutes (route table), GatewayOptions, rate limits
  tests/Founderos.Gateway.Tests/  xUnit: real YARP forwarding to an echo server, auth, CORS, rate limits
```

## Configuration (environment)

| Variable | Required | Default | Meaning |
|---|---|---|---|
| `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY` | yes | | Same values as every service (shared library) |
| `IDENTITY_URL` | yes | | Base URL of identity-profile, e.g. `http://identity-profile:8081` |
| `PRODUCT_URL` | yes | | product-feedback, e.g. `http://product-feedback:8082` |
| `AI_URL` | yes | | ai-advisor, e.g. `http://ai-advisor:8083` |
| `NOTIFICATION_URL` | yes | | notification, e.g. `http://notification:8084` |
| `MATCHING_URL` | yes | | matching-network, e.g. `http://matching-network:8085` |
| `CORS_ORIGINS` | no | `http://localhost:5173` | Comma-separated allowed origins; `*` is refused |
| `RATE_LIMIT_AUTH_PER_MINUTE` | no | `10` | Register, login, refresh: requests per minute per client IP |
| `RATE_LIMIT_API_PER_MINUTE` | no | `600` | All other routes: requests per minute per user (`sub`), or per client IP without a token |
| `RESILIENCE_MODE` | later | | Read from C-03 on; not used yet |

Missing or invalid values stop the gateway at start-up with a message naming each variable. Port: `ASPNETCORE_URLS` / `ASPNETCORE_HTTP_PORTS` (8080; `dotnet run` uses `Properties/launchSettings.json`).

## Behaviour

- **Routes.** Built in code from `GatewayRoutes` (the `CLAUDE.md` table). **The path is forwarded unchanged**, so services map the full public path (`app.MapGet("/api/notifications", ...)`, `POST /api/identity/login`). The query string is kept. A bare prefix (`/api/products`) matches as well as sub-paths.
- **Auth, fail closed.** A valid HS256 JWT (issuer, audience, lifetime, signature) is required everywhere except `/api/identity/register|login|refresh`, `/healthz`, `/readyz`, `/metrics`. Paths that match no route also need a token (then 404). A request with an `Authorization` header whose token does not validate is rejected with 401 **even on the anonymous routes**. The token is forwarded, and services validate it again.
- **Rate limits.** Fixed one-minute windows, no queue. `auth` (anonymous identity routes) per client IP, `api` (everything else) per user. A rejection is `429` problem+json with `Retry-After`, counted in `founderos_gateway_rate_limited_total{policy}`. Requests rejected for a bad token are not counted against the budget.
- **CORS.** Origins from `CORS_ORIGINS`; methods GET, POST, PUT, PATCH, DELETE; request headers `Authorization`, `Content-Type`, `X-Correlation-Id`, `Idempotency-Key`; exposed `X-Correlation-Id`, `Retry-After`, `Location`. Preflight is answered before auth; error responses also carry the CORS headers so the web app can read them.
- **Correlation id.** Created when missing or invalid, echoed on the response, forwarded upstream, and present in every JSON log line.
- **Errors.** Everything the gateway produces itself (401, 404, 429, 502 when a service is down) is `application/problem+json` with `correlationId`.
- **Health.** `/healthz` liveness; `/readyz` has no dependency checks (the gateway has no database or broker).

**Resilience modes (C-03, not yet):** `none` forwards directly; `retry` adds timeouts and retries with back-off; `breaker` adds a circuit breaker; `full` adds rate limiting and idempotency-key handling. The A-03 rate limits are always on; C-03 decides how they combine with `full`.

## Commands

```bash
dotnet build services/gateway/Founderos.Gateway.slnx
dotnet test services/gateway/Founderos.Gateway.slnx
```

Run locally (services on localhost ports):

```bash
set -a && . ./.env && set +a
dotnet run --project services/gateway/src/Founderos.Gateway
curl -i http://localhost:8080/healthz
```
