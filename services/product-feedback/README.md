# product-feedback (.NET), port 8082

Owns products, perspective feedback, price calculators and the readiness score. Database `product_db`, role `svc_product`. Uses Redis for caching (from C-01).

```
services/product-feedback/
  ProductFeedback.slnx
  src/ProductFeedback.Api/       minimal API (Program.cs, Endpoints/, Domain/, Data/ with Migrations/)
  tests/ProductFeedback.Tests/   xUnit: product rules, lookups, API tests (in-memory host, SQLite), event contract
```

Uses `services/_shared/Founderos.Common` for problem+json, correlation id, JSON logs, JWT, health, metrics and the outbox.

**Endpoints** (through the gateway, which forwards the path unchanged):

| Path | Purpose | Backlog |
|---|---|---|
| `/api/products` (CRUD) | tenant-scoped products with category, target market, goals | A-04 (done) |
| `/api/lookups` | categories, target markets, business goals, perspectives (design, technical, price, sustainability, investor) | A-04 (done) |
| `/api/products/{id}/feedback-requests`, `/api/products/{id}/feedback` | structured feedback: 1 to 5 rating per perspective, one suggested change, optional comment | B-01 |
| `/api/calculators/runway`, `burn-rate`, `break-even`, `unit-economics` | pure functions; results cached by input | B-02 |
| `/api/readiness/{productId}` | Investor Readiness Score with gaps; `READINESS_MODE=composition\|readmodel` | C-02 |

## Products and lookups (A-04)

Every route needs a token (any role). Errors are `application/problem+json`; validation errors are 400 with an `errors` object keyed by field (`name`, `category`, `goals[1]`, `Idempotency-Key`, ...).

| Method and path | Purpose | Responses |
|---|---|---|
| `GET /api/lookups` | every dropdown list: `{ categories, targetMarkets, businessGoals, perspectives }`, each a list of `{ code, label, description? }` | 200 |
| `GET /api/lookups/{name}` | one list: `categories`, `target-markets`, `business-goals`, `perspectives` (any case) | 200, 404 |
| `GET /api/products?limit=20&offset=0` | the caller's tenant's products, newest first; `limit` 1 to 100 | 200 `{ items, total, limit, offset }`, 400 |
| `POST /api/products` | **founders only**; optional `Idempotency-Key` header | 201 `Product` with `Location`, 400, 403, 409, 422 |
| `GET /api/products/{id}` | one product | 200, 404 |
| `PUT /api/products/{id}` | full replacement (absent optional fields become null or empty) | 200, 400, 404 |
| `DELETE /api/products/{id}` | hard delete | 204, 404 |

Request body (POST and PUT):

```json
{
  "name": "AgriSense",
  "tagline": "Soil sensors for small farms",
  "description": "Cheap soil moisture sensors with an SMS dashboard.",
  "category": "agritech",
  "targetMarket": "rural",
  "goals": ["validate-idea", "raise-funding"],
  "websiteUrl": "https://agrisense.example"
}
```

`Product` has the same fields plus `id`, `ownerId`, `createdAt`, `updatedAt`.

### Rules

- **Required:** `name` (at most 120 characters), `category`, `targetMarket`. Optional: `tagline` (160), `description` (4000), `goals` (at most 5), `websiteUrl` (absolute `http`/`https`, 300).
- **Codes** come from `/api/lookups`. Input is matched case-insensitively and stored in canonical lower case; duplicate goals are dropped (first order kept). The lists live in code (`Domain/Lookups.cs`), not in the database: they change only with a release and travel in `product.created.v1`. Adding a code is backward compatible; renaming or removing one is a contract change.
- **Text** is trimmed; name and tagline also collapse inner whitespace; empty optional text is stored as null.
- **Tenancy:** every query filters by `tid` from the token. A product of another tenant answers 404 (not 403), so ids do not leak. `ownerId` is the `sub` of the founder who created it.
- **Roles:** only founders create products (403 otherwise). Investors and mentors will see other tenants' products only through feedback requests (B-01).
- **Idempotency-Key** (1 to 200 visible ASCII characters, a UUID is a good choice): the first `POST` with a key stores it per tenant together with a SHA-256 of the normalised request. A repeat with the same key and the same request (after normalisation) returns **201 with the first product** and `Idempotent-Replayed: true`; no second row and no second event. The same key with a different body is **422**. If the product created with the key was deleted, a replay is **409**. Parallel requests with one key create one product (the primary key of `idempotency_keys` decides; the loser replays). Keys are kept forever for now (no clean-up job).

## Events

| Event | When | Data |
|---|---|---|
| `product.created.v1` | after `POST /api/products` (not on a replay) | `productId`, `ownerId`, `name`, `tagline?`, `category`, `targetMarket`, `goals[]`, `createdAt` |

Schema: `contracts/events/schemas/product.created.v1.schema.json`, example: `contracts/events/examples/product.created.v1.json`. The envelope `tenantId` is the founder's tenant. Staged in `outbox_messages` in the same transaction as the product and published by the shared outbox publisher. Updates and deletes publish nothing yet (no consumer needs them in Tier 1).

Later: `product.financials-updated.v1` (B-02), `feedback.added.v1` (B-01). **Consumes** (C-02): `identity.profile-updated.v1`, `network.connection-accepted.v1` (readiness read model).

## Readiness score and caching (later)

**Readiness score (C-02):** `RS = sum(w_k * c_k)`, components 0 to 100, weights 20 profile and team, 30 financial health, 30 validation and traction, 20 peer feedback. `composition` calls the owning services on each request; `readmodel` keeps a local model built from events and caches the result in Redis. Both must return the same score for the same data.

**Caching:** `CACHE_MODE=off|ttl|event` (C-01).

## Configuration

Environment variables only: `DB_CONNECTION` (required), `RABBITMQ_URL` (required), `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`. `REDIS_URL` is not used yet (C-01). Port: `ASPNETCORE_HTTP_PORTS=8082` (the launch profile uses 8082 too). Migrations are applied at start-up (retried for about a minute while PostgreSQL starts).

## Run locally

```bash
docker compose up -d postgres rabbitmq          # from the repository root, after cp .env.example .env
cd services/product-feedback
set -a; . ../../.env; set +a
export DB_CONNECTION="Host=localhost;Port=5432;Database=product_db;Username=svc_product;Password=svc_product_dev"
export RABBITMQ_URL="amqp://founderos:founderos_dev@localhost:5672/"
dotnet run --project src/ProductFeedback.Api
```

Tests (no Docker needed; the API tests use SQLite in memory and mint tokens with the shared `JwtTokenIssuer`):

```bash
dotnet test services/product-feedback/ProductFeedback.slnx
```

New migration after a model change:

```bash
dotnet tool install --global dotnet-ef --version "10.0.*"
dotnet ef migrations add <Name> --project services/product-feedback/src/ProductFeedback.Api --output-dir Data/Migrations
```

## Not here yet

- Feedback requests and feedback (B-01), calculators (B-02), readiness score (C-02), Redis caching (C-01).
- OpenAPI at `/swagger` (B-08).
