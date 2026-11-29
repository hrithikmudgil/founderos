# ADR-0003: RabbitMQ over Kafka, with a transactional outbox

- Status: Accepted
- Date: 2026-11-24

## Context

Six services exchange a modest volume of domain events (registrations, profile updates, feedback, connections, AI results). We need reliable delivery, simple routing, a management UI, and a setup that runs on a laptop and in CI.

## Decision

- Use **RabbitMQ** with one topic exchange `founderos.events`; the routing key is the event type. Each consumer service has its own durable queue bound to the keys it needs.
- Producers use a **transactional outbox**: the event is stored in the same database transaction as the state change, and a background publisher sends it. Delivery is **at-least-once**; consumers are **idempotent** (de-duplicate by event id).
- Events are JSON with the envelope in `contracts/events/envelope.schema.json`.

## Consequences

- No event is lost when the broker is down at write time; duplicates are possible and handled.
- Ordering is only guaranteed per queue; consumers must not assume global order.
- No long-term event log or replay. If replay is needed later, Kafka is the upgrade path (listed as future work).

## Alternatives considered

- **Kafka**: better for replay and very high throughput, but heavier to run and operate for this scale.
- **Direct HTTP calls between services only**: simpler, but couples availability and cannot demonstrate the event-driven read model (E3).
