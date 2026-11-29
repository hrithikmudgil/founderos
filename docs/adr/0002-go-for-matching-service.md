# ADR-0002: Go for the matching and network service

- Status: Accepted
- Date: 2026-11-24

## Context

The project should show that microservices can use different languages behind the same contracts. Every extra language adds build, CI and debugging cost, and time is short. The matching engine ranks many candidates per request and is a natural place for concurrency and low memory use.

## Decision

Write **matching-network in Go**. It is the only non-.NET service. Contracts are language-neutral: REST described by OpenAPI, events by the JSON Schema envelope in `contracts/events`.

## Consequences

- A separate CI job (`go vet`, `go test`) and Dockerfile.
- A small Go messaging helper must mirror the .NET envelope and de-duplicate by event id. Contract tests (sample events validated against schemas) keep both sides honest.
- Small container image and fast start-up, which helps the Kubernetes smoke test.

## Alternatives considered

- **All .NET**: least effort, but no polyglot evidence.
- **Java for the one service**: workable; Go is faster to build and containerise for a service of this size.
- **A second non-.NET service**: doubles the cross-language effort for little extra credit.
