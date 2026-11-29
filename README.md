# FounderOS

A microservices platform that helps early-stage entrepreneurs get **multi-perspective feedback** on a product, **matches** them with investors and other founders, and produces an **AI growth action plan**. M.Tech (CSE) project, UIET, Maharshi Dayanand University, Rohtak, Aug to Dec 2026.

Status: [docs/STATUS.md](docs/STATUS.md) | Product brief: [docs/product-brief.md](docs/product-brief.md) | Plan: [docs/plan.md](docs/plan.md) | Backlog: [docs/backlog.md](docs/backlog.md) | How to work with Claude Code: [docs/workflow.md](docs/workflow.md) | Decisions: [docs/adr](docs/adr)

## Architecture

```mermaid
flowchart TB
    web["Vue 3 SPA"] --> gw["API Gateway (YARP) :8080"]
    gw --> identity["Identity and Profile (.NET) :8081"]
    gw --> product["Product and Feedback (.NET) :8082"]
    gw --> ai["AI Advisor (.NET) :8083"]
    gw --> notify["Notification (.NET) :8084"]
    gw --> match["Matching and Network (Go) :8085"]
    identity --- mq(("RabbitMQ"))
    product --- mq
    ai --- mq
    notify --- mq
    match --- mq
```

Each service owns its database (PostgreSQL). Redis is used for caching. Services talk synchronously through REST and asynchronously through versioned events with a transactional outbox.

## Quick start (infrastructure)

Prerequisite: Docker with the Compose plugin.

```bash
cp .env.example .env
docker compose up -d
docker compose ps        # postgres, redis and rabbitmq should show "healthy"
```

| What | Where |
|---|---|
| RabbitMQ management UI | http://localhost:15672 (user `founderos`, password `founderos_dev`) |
| Mailpit (caught e-mails) | http://localhost:8025 |
| PostgreSQL | `localhost:5432` (databases `identity_db`, `product_db`, `matching_db`, `notification_db`, `ai_db`) |
| Redis | `localhost:6379` |

The databases are created on first start only. To start from scratch: `docker compose down -v`.

## Quick start (whole stack)

```bash
cp .env.example .env
docker compose --profile apps up -d --build   # first build takes a few minutes
docker compose --profile apps ps              # every service should show "healthy"
deploy/compose-smoke.sh                       # optional: register, log in, add product ... through the gateway
```

| What | Where |
|---|---|
| Web app | http://localhost:5173 |
| API gateway (the only public API) | http://localhost:8080 |
| Services (debugging only) | identity-profile 8081, product-feedback 8082, ai-advisor 8083, notification 8084, matching-network 8085 |

Stop with `docker compose --profile apps down` (add `-v` to delete the data). In a Claude Code cloud session, run `deploy/cloud-env/docker-proxy.sh` first and add `-f docker-compose.yml -f deploy/cloud-env/compose.proxy.yml` (see [deploy/README.md](deploy/README.md)).

## Repository layout

```
services/   gateway, identity-profile, product-feedback, ai-advisor, notification (.NET); matching-network (Go)
web/        Vue 3 application
contracts/  event envelope, event catalogue, examples
deploy/     Postgres init, Kubernetes manifests (later)
loadtest/   k6 scripts for experiments E1 to E4
docs/       plan, backlog, status, ADRs, results, report notes
```

## Working agreement

Branch `feat/<id>-<slug>` from `main`, pull request, squash-merge when the `ci-ok` check is green. See [CLAUDE.md](CLAUDE.md) for conventions that every service follows.
