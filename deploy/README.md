# deploy

| Path | Purpose |
|---|---|
| `postgres/init/` | SQL that creates one database and one role per service on first start |
| `k8s/` | Kubernetes manifests for kind (backlog item C-05, not yet created) |
| `cloud-env/setup.sh` | Setup script for the Claude Code cloud environment; installs the .NET 10 SDK (see `docs/workflow.md`) |

Compose profiles (root `docker-compose.yml`):

| Profile | Contents | Added by |
|---|---|---|
| _(default)_ | PostgreSQL, Redis, RabbitMQ, Mailpit | Stage 0 |
| `apps` | the six services and the web app | A-09 |
| `observability` | Prometheus and Grafana | C-04 |

Local connection strings (outside Docker), for example:
`Host=localhost;Port=5432;Database=identity_db;Username=svc_identity;Password=svc_identity_dev`
Inside the Compose network use `Host=postgres`.
