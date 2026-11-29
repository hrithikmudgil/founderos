# Event contracts

- Exchange: `founderos.events` (topic). Routing key = event `type`.
- Envelope: [envelope.schema.json](envelope.schema.json). Example: [examples/identity.user-registered.v1.json](examples/identity.user-registered.v1.json).
- Producers write events through a **transactional outbox**. Consumers are **idempotent** and de-duplicate by `id`. Delivery is at-least-once.
- Naming: `<producer>.<event-name>.v<major>`. A breaking change creates a new major version; the old one is supported until all consumers move.
- Every event gets a JSON Schema for `data` and an example in this folder (backlog item B-08). CI validates the examples.

## Catalogue

| Event | Producer | Consumers | Main `data` fields |
|---|---|---|---|
| `identity.user-registered.v1` | identity-profile | notification | userId, email, displayName, role |
| `identity.profile-updated.v1` | identity-profile | matching-network, product-feedback (readiness read model) | userId, role, sector, stage, city, offers[], asks[], investor: sectors[], stages[], ticketMin, ticketMax, geographies[], completeness |
| `product.created.v1` | product-feedback | matching-network, ai-advisor | productId, name, category, targetMarket, goals[] |
| `product.financials-updated.v1` | product-feedback | readiness read model | productId, cash, monthlyBurn, runwayMonths, unitEconomics |
| `feedback.added.v1` | product-feedback | notification, readiness read model | productId, feedbackId, perspective, rating |
| `network.connection-requested.v1` | matching-network | notification | requestId, fromUserId, toUserId, message |
| `network.connection-accepted.v1` | matching-network | notification, readiness read model | requestId, fromUserId, toUserId |
| `ai.analysis-completed.v1` | ai-advisor | notification | jobId, productId, provider (gemini, rules, mock) |

Field lists are a starting point; the owning backlog item finalises them and commits the schema.
