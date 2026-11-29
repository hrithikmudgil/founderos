# matching-network (Go), port 8085

Ranks investors and other founders for a user, and manages connection requests. Database `matching_db`, role `svc_matching`. Uses Redis for caching. Why Go: [ADR-0002](../../docs/adr/0002-go-for-matching-service.md).

**Layout (suggested):** `cmd/server`, `internal/{api,matching,connections,store,events}`. HTTP router: chi. Migrations: golang-migrate or plain SQL files.

**Endpoints** (through the gateway):

| Method and path | Purpose |
|---|---|
| `GET /api/matching/investors` | filters `sector`, `stage`, `city`, `productId`; ranked, with per-factor explanation |
| `GET /api/matching/founders` | same for Offers/Asks matching between founders |
| `POST /api/connections` | send a request (`toUserId`, `message`) |
| `PATCH /api/connections/{id}` | `{ "action": "accept" \| "reject" }` |
| `GET /api/connections` | filter by `status` |

**Data:** a read-only projection of public profile data, built from `identity.profile-updated.v1` (intentionally cross-tenant, see ADR-0001), plus connection requests.

**Scoring** (every factor in [0, 1], weights sum to 1, weights come from configuration, score = 100 x weighted sum):

```
investor:  S = 100 * (w1*Sector + w2*Stage + w3*TicketFit + w4*Geography)
founder:   S = 100 * (w1*OA(a,b) + w2*Sector + w3*Stage + w4*City)
OA(a,b)  = 1/2 * ( |Offers(a) ∩ Asks(b)| / |Asks(b)| + |Offers(b) ∩ Asks(a)| / |Asks(a)| )
```

Return the factor values with each match so the UI can explain it. Guard against empty sets (treat the term as 0).

**Caching:** `CACHE_MODE=off|ttl|event`; with `event`, `identity.profile-updated.v1` invalidates affected keys. Expose hit and miss counters.

**Events published:** `network.connection-requested.v1`, `network.connection-accepted.v1`. The event envelope must match `contracts/events/envelope.schema.json`; de-duplicate consumed events by id.

**Backlog:** A-06 (skeleton, projection, simple ranking), B-03 (strategies, filters), B-04 (connections), C-01 (cache modes).
