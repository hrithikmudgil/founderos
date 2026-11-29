# identity-profile (.NET), port 8081

Owns users, roles, tenants and profiles. Database `identity_db`, role `svc_identity`. Backlog: A-02.

```
services/identity-profile/
  IdentityProfile.slnx
  src/IdentityProfile.Api/       minimal API (Program.cs, Endpoints/, Domain/, Data/ with Migrations/)
  tests/IdentityProfile.Tests/   xUnit: domain rules, API tests (in-memory host, SQLite), event contracts
```

Uses `services/_shared/Founderos.Common` for problem+json, correlation id, JSON logs, JWT, health, metrics and the outbox.

## Endpoints

Through the gateway under `/api/identity` (the gateway forwards the path unchanged). Errors are `application/problem+json`; validation errors are 400 with an `errors` object keyed by field (`email`, `founder.stage`, `investor.stages[2]`, ...).

| Method and path | Auth | Purpose | Responses |
|---|---|---|---|
| `POST /register` | no | `{ email, password, displayName, role }`; role is `Founder`, `Investor` or `Mentor` (any case). Creates a tenant, the user and an empty profile | 201 `AuthResponse`, 400, 409 (e-mail taken) |
| `POST /login` | no | `{ email, password }` | 200 `AuthResponse`, 401 |
| `POST /refresh` | no | `{ refreshToken }`; returns a new access token **and a new refresh token**; the old one is revoked | 200 `AuthResponse`, 401 |
| `GET /me` | yes | current user | 200 `{ userId, tenantId, email, displayName, role, createdAt }` |
| `GET /profile` | yes | current user's profile | 200 `ProfileResponse` |
| `PUT /profile` | yes | replaces the profile (full replacement, not a patch) | 200 `ProfileResponse`, 400 |

`AuthResponse`: `{ accessToken, refreshToken, expiresIn, tokenType: "Bearer", user: <me> }`. `expiresIn` is in seconds (900).

`PUT /profile` body (the section of the other role must be absent; mentors send only the common fields):

```json
{
  "displayName": "Asha Verma",
  "city": "Rohtak",
  "bio": "Soil sensors for small farms.",
  "founder":  { "startupName": "AgriSense", "sector": "AgriTech", "stage": "mvp", "teamSize": 4,
                "offers": ["IoT hardware"], "asks": ["Backend development", "GST compliance"] },
  "investor": { "sectors": ["FinTech"], "stages": ["seed", "series-a"],
                "ticketMin": 2500000, "ticketMax": 20000000, "geographies": ["India"] }
}
```

`ProfileResponse` has the same shape plus `userId`, `role`, `completeness` and `updatedAt`; the section of the other role is `null`. `displayName` is optional on PUT (unchanged if absent).

### Rules

- **Stages:** `idea`, `mvp`, `pre-seed`, `seed`, `series-a`, `series-b`, `growth`. Input is case-insensitive and spaces become dashes (`"Series A"` becomes `series-a`).
- **Text** is trimmed and inner whitespace collapsed; an empty string is stored as null. Lists drop empty items and duplicates (case-insensitive, first spelling kept). At most 20 items of 60 characters. Other limits: city 80, bio 2000, startup name 120, sector 60, display name 100, team size 1 to 100000, ticket sizes 0 or more with `ticketMin <= ticketMax` (whole currency units, INR in the demo).
- **Completeness** (0 to 100, rounded): share of the role's fields that are filled. Founder (8): startup name, sector, stage, city, team size, bio, at least one offer, at least one ask. Investor (6): sectors, stages, ticket range (both ends), geographies, city, bio. Mentor (2): city, bio. It feeds the readiness score (C-02).
- **Passwords:** 8 to 128 characters, hashed with ASP.NET Core Identity's `PasswordHasher` (PBKDF2). E-mail is unique across the platform, compared case-insensitively. Login answers the same 401 for an unknown e-mail and a wrong password.
- **Tokens:** JWT HS256 with claims `sub` (user id), `role`, `tid` (tenant id); 15 minutes. Refresh tokens are 256-bit random values, valid 7 days, stored only as SHA-256 hashes, and rotated on every refresh. Presenting a refresh token that was already used revokes all of the user's active refresh tokens (theft detection). Clients must therefore not refresh twice in parallel with the same token (the web client should share one in-flight refresh).
- **Tenancy:** registration creates one tenant per account. All queries filter by `sub` and `tid` from the token.

## Events (transactional outbox)

| Event | When | Data |
|---|---|---|
| `identity.user-registered.v1` | after registration | `userId`, `email`, `displayName`, `role` |
| `identity.profile-updated.v1` | after every successful `PUT /profile` | the full public profile (no e-mail), flat: `userId`, `role`, `displayName`, `city`, `bio`, founder fields, investor fields, `completeness`, `updatedAt` |

Schemas: `contracts/events/schemas/`, examples: `contracts/events/examples/`. The envelope `tenantId` is the user's tenant. The event is staged in `outbox_messages` in the same transaction as the change and published by the shared outbox publisher.

## Configuration

Environment variables only: `DB_CONNECTION` (required), `RABBITMQ_URL` (required), `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`. Port: `ASPNETCORE_HTTP_PORTS=8081` (the launch profile uses 8081 too). Migrations are applied at start-up (retried for about a minute while PostgreSQL starts).

## Run locally

```bash
docker compose up -d postgres rabbitmq          # from the repository root, after cp .env.example .env
cd services/identity-profile
set -a; . ../../.env; set +a
export DB_CONNECTION="Host=localhost;Port=5432;Database=identity_db;Username=svc_identity;Password=svc_identity_dev"
export RABBITMQ_URL="amqp://founderos:founderos_dev@localhost:5672/"
dotnet run --project src/IdentityProfile.Api
```

Tests (no Docker needed; the API tests use SQLite in memory):

```bash
dotnet test services/identity-profile/IdentityProfile.slnx
```

New migration after a model change:

```bash
dotnet tool install --global dotnet-ef --version "10.0.*"
dotnet ef migrations add <Name> --project services/identity-profile/src/IdentityProfile.Api --output-dir Data/Migrations
```

## Not here yet

- `Idempotency-Key` handling (C-03). Registration is already safe to retry in effect: a second attempt with the same e-mail returns 409.
- Rate limiting on the auth endpoints (C-06; the gateway limits per route from A-03).
- OpenAPI at `/swagger` (B-08). Logout and password reset are not in Tier 1.
