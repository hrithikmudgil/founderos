# deploy

| Path | Purpose |
|---|---|
| `postgres/init/` | SQL that creates one database and one role per service on first start |
| `k8s/` | Kubernetes manifests for kind (backlog item C-05, not yet created) |
| `cloud-env/setup.sh` | Setup script for the Claude Code cloud environment; installs the .NET 10 SDK (see `docs/workflow.md`) |
| `cloud-env/docker-proxy.sh`, `cloud-env/compose.proxy.yml` | Cloud sessions only: lets Docker builds go through the session's HTTPS proxy (below) |
| `compose-smoke.sh` | Smoke test of the `apps` profile through the gateway; CI job `images` runs it |
| `seed/seed.sh`, `seed/seed-v1.json` | Demo founders, investors and products through the gateway (A-10); CI job `images` runs it after the smoke test. Usage: root [README](../README.md#demo-data-seed-v1), walk-through: [docs/demo.md](../docs/demo.md) |

Compose profiles (root `docker-compose.yml`):

| Profile | Contents | Added by |
|---|---|---|
| _(default)_ | PostgreSQL, Redis, RabbitMQ, Mailpit | Stage 0 |
| `apps` | the six services and the web app, built from the Dockerfiles below | A-09 |
| `observability` | Prometheus and Grafana | C-04 |

Local connection strings (outside Docker), for example:
`Host=localhost;Port=5432;Database=identity_db;Username=svc_identity;Password=svc_identity_dev`
Inside the Compose network use `Host=postgres`.

## Images (A-09)

| Image | Dockerfile | Build context | Port | Runtime base |
|---|---|---|---|---|
| `founderos/gateway:dev` | `services/gateway/Dockerfile` | `services/` | 8080 | `dotnet/aspnet:10.0-alpine` |
| `founderos/identity-profile:dev` | `services/identity-profile/Dockerfile` | `services/` | 8081 | `dotnet/aspnet:10.0-alpine` |
| `founderos/product-feedback:dev` | `services/product-feedback/Dockerfile` | `services/` | 8082 | `dotnet/aspnet:10.0-alpine` |
| `founderos/ai-advisor:dev` | `services/ai-advisor/Dockerfile` | `services/` | 8083 | `dotnet/aspnet:10.0-alpine` |
| `founderos/notification:dev` | `services/notification/Dockerfile` | `services/` | 8084 | `dotnet/aspnet:10.0-alpine` |
| `founderos/matching-network:dev` | `services/matching-network/Dockerfile` | `services/matching-network/` | 8085 | `alpine:3.22` (static Go binary) |
| `founderos/web:dev` | `web/Dockerfile` | `web/` | 5173 | `nginx-unprivileged:1.27-alpine` |

- The .NET images use `services/` as build context because every project references `../_shared`. They restore from the `.csproj` files first, so the NuGet layer stays cached until a project file changes.
- Every image runs as a non-root user and has a `HEALTHCHECK`: `/readyz` for the services (database and broker; Redis too for ai-advisor in cache modes), `/healthz` of nginx for the web app. Compose starts the gateway only when all five services are healthy, and the web app when the gateway is healthy. The migrations run at service start-up.
- Inside Compose the apps reach each other by service name (`postgres`, `rabbitmq`, `redis`, `mailpit`, `identity-profile`, ...). `docker-compose.yml` sets these addresses itself; from `.env` it reads only the shared values (JWT, RabbitMQ user and password, gateway CORS and rate limits, AI settings). The `localhost` URLs in `.env` are for `dotnet run` / `go run` on the host.
- The web bundle gets the gateway URL at build time. The browser calls it, so it is the published address (`http://localhost:8080`), not `http://gateway:8080`. Change it with `WEB_API_BASE_URL` in `.env` and rebuild the `web` image. If the web app is served from another origin, add it to `CORS_ORIGINS`.
- `deploy/compose-smoke.sh` waits for every app container to be healthy, then (through the gateway) registers an investor and a founder, logs in, saves both profiles, lists the lookups, adds a product (and replays it with the same `Idempotency-Key`), waits for the welcome notification and the Mailpit e-mail, waits for the investor to be ranked for the founder, runs an AI analysis, and loads the web app. It uses four auth calls per run, so with the default `RATE_LIMIT_AUTH_PER_MINUTE=10` run it at most twice a minute.

### Cloud sessions

In a Claude Code cloud session, build containers cannot reach NuGet, npm or the Go proxy: outbound HTTPS goes through a proxy on the host's `127.0.0.1` that re-signs TLS with its own CA. Once per session:

```bash
deploy/cloud-env/docker-proxy.sh
docker compose -f docker-compose.yml -f deploy/cloud-env/compose.proxy.yml --profile apps up -d --build
deploy/compose-smoke.sh
```

The script starts `dockerd` if needed and adds the proxy CA to local copies of the three build-stage base images (same tags, local only). The override builds on the host network and passes `HTTPS_PROXY` as a build argument, which Docker does not keep in the image. The committed Dockerfiles stay unchanged; GitHub Actions and laptops need neither file.
