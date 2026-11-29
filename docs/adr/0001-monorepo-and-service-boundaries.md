# ADR-0001: Monorepo, six components, and the tenancy model

- Status: Accepted
- Date: 2026-11-24

## Context

The project has one author, about 19 working days, and is graded on architecture and measured results. We need independent deployability and clear data ownership without the overhead of many repositories or many shallow services.

## Decision

- **One monorepo** with one folder per service, shared contracts, and one CI pipeline.
- **Six components**: gateway, identity-profile, product-feedback, ai-advisor, notification (all .NET) and matching-network (Go). Financial planning is a module of product-feedback (it serves the price perspective), not a separate service.
- **Boundary rule**: a service exists only if it has its own data, or a different scaling or failure profile, or a different security need.

| Service | Reason to be separate |
|---|---|
| gateway | Cross-cutting concerns in one place |
| identity-profile | Security isolation; owns users and profiles |
| product-feedback | Core domain data; read-heavy and compute-heavy; main caching target |
| ai-advisor | Slow, quota-limited, failure-prone dependency that needs its own queue, cache and breaker |
| matching-network | CPU-heavy ranking; read-heavy; polyglot demonstration (ADR-0002) |
| notification | Asynchronous by nature; must not slow the request path |

- **Database per service** on one PostgreSQL instance: separate databases and roles, no cross-database access.
- **Tenancy**: a tenant is a founder's organisation. Private data (products, financials, feedback requests, notifications) carries `tenant_id` and is filtered by it. Discovery needs cross-tenant reads, so matching-network keeps a **read-only projection of public profile data** built from events. This is a deliberate exception, not a leak.

## Consequences

- One pull request can change a contract and its consumers; one CI run checks everything.
- Cross-service reads (for example the readiness score) cannot use joins; they use API composition or an event-driven read model. That trade-off is experiment E3.
- Services share a .NET library (`Founderos.Common`), which couples their build but removes duplicate plumbing.

## Alternatives considered

- **One repository per service**: cleaner ownership, but slower for one author and harder to keep contracts in sync.
- **More, smaller services** (separate financial, feedback, validation): more to build and operate in the time available, with little extra evaluation value.
- **Strict tenant filtering everywhere**: would make discovery and matching impossible.
