# Event contracts

- Exchange: `founderos.events` (topic). Routing key = event `type`.
- Envelope: [envelope.schema.json](envelope.schema.json). Example: [examples/identity.user-registered.v1.json](examples/identity.user-registered.v1.json).
- Producers write events through a **transactional outbox**. Consumers are **idempotent** and de-duplicate by `id`. Delivery is at-least-once.
- Naming: `<producer>.<event-name>.v<major>`. A breaking change creates a new major version; the old one is supported until all consumers move.
- Every event gets a JSON Schema for `data` in [schemas/](schemas/) (`<type>.schema.json`) and an example in [examples/](examples/) (`<type>.json`). Done so far: the two `identity.*` events (A-02) and `product.created.v1` (A-04). notification (A-05) consumes `identity.user-registered.v1` as committed. The rest follow with their backlog items; B-08 adds CI validation of every example.
- Nulls inside `data` are omitted on the wire, so an absent optional field means null.
- Read string values with a real JSON decoder. The .NET producers escape some characters inside strings, for example `+` as `\u002B` (`"updatedAt":"2026-11-29T10:26:34.56\u002B00:00"`). Go consumers use `events.Timestamp` for date-times in `data` (services/matching-network/README.md).

## Catalogue

| Event | Producer | Consumers | Main `data` fields |
|---|---|---|---|
| `identity.user-registered.v1` | identity-profile | notification | userId, email, displayName, role ([schema](schemas/identity.user-registered.v1.schema.json)) |
| `identity.profile-updated.v1` | identity-profile | matching-network, product-feedback (readiness read model) | Full public profile, flat, no e-mail: userId, role, displayName, city, bio; founder: startupName, sector, stage, teamSize, offers[], asks[]; investor: sectors[], stages[], ticketMin, ticketMax, geographies[]; completeness, updatedAt ([schema](schemas/identity.profile-updated.v1.schema.json)) |
| `product.created.v1` | product-feedback | matching-network, ai-advisor | productId, ownerId, name, tagline?, category, targetMarket, goals[], createdAt; codes from `/api/lookups` ([schema](schemas/product.created.v1.schema.json)) |
| `product.financials-updated.v1` | product-feedback | readiness read model | productId, cash, monthlyBurn, runwayMonths, unitEconomics |
| `feedback.added.v1` | product-feedback | notification, readiness read model | productId, feedbackId, perspective, rating |
| `network.connection-requested.v1` | matching-network | notification | requestId, fromUserId, toUserId, message |
| `network.connection-accepted.v1` | matching-network | notification, readiness read model | requestId, fromUserId, toUserId |
| `ai.analysis-completed.v1` | ai-advisor | notification | jobId, productId, provider (gemini, rules, mock) |

Field lists are a starting point; the owning backlog item finalises them and commits the schema.
