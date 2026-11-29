# contracts

Language-neutral contracts shared by the .NET and Go services.

- `events/`: event envelope, catalogue and examples (see `events/README.md`).
- REST: each service serves its OpenAPI document at `/swagger` (backlog item B-08). Route prefixes through the gateway are listed in `CLAUDE.md`.

Rule: change a contract here first, then change the code, and mention it in the pull request.
