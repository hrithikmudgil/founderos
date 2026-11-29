# web (Vue 3, Vite, TypeScript, Pinia, Vue Router, Tailwind), dev port 5173

Minimal UI. It talks only to the gateway (`VITE_API_BASE_URL`, default `http://localhost:8080`). Effort goes into the backend; keep screens plain and working.

The thirteen-step journey in four phases:

| Phase | Screens | Backlog |
|---|---|---|
| 1. Onboard | landing, login and register, profile | A-08 (done) |
| 2. Describe product | add product (category, target market, goals as dropdowns), my products | A-08 (done) |
| 3. Analyse and get feedback | AI analysis, select perspectives, matches, receive feedback, connection requests | B-07 |
| 4. Act | AI growth action plan, personal dashboard (readiness score, notifications) | B-07, C-02 |

The notifications list (`/notifications`, with an unread badge in the header) is also part of A-08.

## Commands

```bash
cd web
npm ci
npm run dev        # http://localhost:5173, needs the gateway on :8080 (CORS allows :5173)
npm test           # vitest: API client, normalisers, profile form, router guards, login view
npm run build      # vue-tsc type check + vite build into dist/
```

Point the app at another gateway with `web/.env.local` (see `web/.env.example`): `VITE_API_BASE_URL=http://host:8080`. It is read at build time.

## Layout

```
src/
  api/client.ts        fetch wrapper: bearer token, shared refresh, problem+json -> ApiError, Idempotency-Key
  api/index.ts         the one client instance and the endpoint functions (identity, products, notifications)
  api/types.ts         request and response shapes
  api/normalise.ts     tolerant mapping for /api/lookups and /api/notifications (see "Contracts")
  api/problem.ts       ApiError, field errors, user-facing messages
  stores/              Pinia: auth (current user), notifications (list, unread count)
  router/index.ts      routes and guards (requiresAuth, guestOnly, Founder-only add product)
  lib/                 profile form mapping, form error helper
  views/, components/  screens
```

## Auth

- Tokens live **in memory only**, inside the API client (no `localStorage`, no cookies). A page reload therefore logs the user out; the router sends them to `/login?redirect=...` and back after login. Changing this needs an ADR.
- On a 401 the client calls `POST /api/identity/refresh` once and retries the request. Concurrent 401s **share one in-flight refresh**, because identity-profile rotates refresh tokens and treats a reused one as theft (it would revoke every session).
- If the refresh is rejected, the tokens are cleared and the user is sent to the login page with "Your session ended". A network error or 5xx during refresh keeps the session.
- Login, register and refresh are sent without the `Authorization` header (the gateway rejects an invalid token even on anonymous routes).

## Errors

Every non-2xx response becomes an `ApiError` carrying the problem+json body. Forms show the message in a banner with the `correlationId`, and the `errors` object of a 400 next to each field (keys are compared in camelCase per segment, for example `founder.stage`). Network failures (status 0), 429 and 502/503/504 get plain-language messages.

## Contracts

identity-profile (A-02) and product-feedback (A-04) are used exactly as documented in their READMEs (`services/identity-profile/README.md`, `services/product-feedback/README.md`): `GET /api/lookups` gives `{ categories, targetMarkets, businessGoals, perspectives }` of `{ code, label }`, `POST /api/products` takes `{ name, description, category, targetMarket, goals[] }` (codes, at most 5 goals) with one `Idempotency-Key` per form, and `GET /api/products` returns `{ items, total, limit, offset }`. The optional `tagline` and `websiteUrl` are not in the form yet.

notification (A-05) returns exactly the shapes below (a bare list, newest first; see `services/notification/README.md`). The normaliser also accepts close variants (`{ items: [...] }`, `isRead`/`readAt`, `message` for `body`). If notification changes its shape, change `src/api/index.ts` and `src/api/normalise.ts` only.

| Call | Expected |
|---|---|
| `GET /api/notifications[?unread=true]` | list (or `{ items }`) of `{ id, type, title, body, createdAt, readAt }` |
| `PATCH /api/notifications/{id}/read` | 204 (or 200) |
