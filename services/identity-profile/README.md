# identity-profile (.NET), port 8081

Owns users, roles and profiles. Database `identity_db`, role `svc_identity`.

**Endpoints** (through the gateway under `/api/identity`):

| Method and path | Purpose |
|---|---|
| `POST /register` | email, password, displayName, role (Founder, Investor, Mentor); creates the tenant |
| `POST /login` | returns `accessToken`, `refreshToken`, `expiresIn` |
| `POST /refresh` | new access token from a refresh token |
| `GET /me` | current user and role |
| `GET /profile`, `PUT /profile` | founder: startup name, sector, stage, city, team size, bio, `offers[]`, `asks[]`; investor: `sectors[]`, `stages[]`, ticket range, `geographies[]` |

**JWT claims:** `sub`, `role`, `tid`. Access token 15 minutes, refresh token 7 days. Passwords hashed with ASP.NET Core Identity's hasher.

**Events published (outbox):** `identity.user-registered.v1`, `identity.profile-updated.v1` (see `contracts/events/README.md`).

**Backlog:** A-02.
