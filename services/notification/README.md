# notification (.NET), port 8084

Turns events into in-app notifications and e-mails. Database `notification_db`, role `svc_notification`.

```
services/notification/
  Notification.slnx
  src/Notification.Api/          minimal API (Program.cs, Endpoints/, Domain/, Handlers/, Email/, Data/ with Migrations/)
  tests/Notification.Tests/      xUnit: welcome text, SMTP settings, event handling, e-mail retries, API (in-memory host, SQLite)
```

Uses `services/_shared/Founderos.Common` for problem+json, correlation id, JSON logs, JWT, health, metrics and the idempotent RabbitMQ consumer.

## Endpoints

Through the gateway, which forwards the path unchanged. Every route needs a token (any role). A caller sees only their own notifications: rows are filtered by `tid` **and** `sub` from the token.

| Method and path | Purpose | Responses |
|---|---|---|
| `GET /api/notifications[?unread=true][&limit=50]` | the caller's notifications, newest first; `limit` 1 to 200 (default 50) | 200 list of `Notification`, 400 (bad `limit`) |
| `PATCH /api/notifications/{id}/read` | mark one as read; repeating keeps the first `readAt` | 204, 404 (unknown, or someone else's) |

`Notification` (the shape the web app expects, `web/README.md`):

```json
{
  "id": "01a226b1-8fdc-7210-854e-1e0a5a50c15a",
  "type": "welcome",
  "title": "Welcome to FounderOS, Asha Verma!",
  "body": "Start by completing your profile with your Offers and Asks, then add your first product ...",
  "createdAt": "2026-11-29T09:45:00.636567+00:00",
  "readAt": null
}
```

`type` values so far: `welcome` (A-05). B-04 adds the connection types.

## Events consumed

Queue `notification` on `founderos.events`, bound to the types below. The shared consumer records each event id in `processed_events` in the same transaction as the handler's rows, so a redelivered event changes nothing. As a second guard, `notifications` has a unique index on `(source_event_id, user_id)` and the handler checks it first.

| Event | Result | Backlog |
|---|---|---|
| `identity.user-registered.v1` | welcome notification with a next step for the role (Founder, Investor, Mentor) and a welcome e-mail to `data.email` | A-05 (done) |
| `network.connection-requested.v1`, `network.connection-accepted.v1` | connection alerts (in-app and e-mail) | B-04 |
| `feedback.added.v1`, `ai.analysis-completed.v1` | "new feedback" and "analysis ready" | B-01, B-05 |

The recipient's tenant is the envelope `tenantId`. An event without `tenantId` or `data.userId` is rejected (requeued once, then dead-lettered to `notification.dlq`), because nobody could ever read the notification. An invalid e-mail address still creates the in-app notification, without an e-mail.

## E-mail

- The handler does not talk to SMTP. It writes the e-mail into `email_messages` in the same transaction as the notification (an e-mail outbox). A background sender delivers due rows, oldest first, through plain SMTP (`SMTP_HOST`, `SMTP_PORT`; Mailpit `localhost:1025` in dev, messages at http://localhost:8025).
- A failed send is retried after 5 s, 10 s, 20 s, ... (at most 5 minutes apart); after 6 attempts the row is `failed`. A broken SMTP server therefore never blocks the queue or loses an in-app notification.
- Delivery is at-least-once: a crash between the SMTP send and the database update re-sends that one e-mail. Every e-mail carries `X-FounderOS-Message-Id` (the row id). With several replicas two senders could pick the same row (no row locking yet).
- Without `SMTP_HOST` e-mail is off: only in-app notifications are created, and the start-up log says so.
- Sender address: `FounderOS <no-reply@founderos.local>`. No TLS or SMTP authentication (development only).

## Metrics

On `/metrics`, next to the shared HTTP and consumer metrics (`founderos_events_consumed_total{type,result}`):

| Metric | Labels |
|---|---|
| `founderos_notifications_created_total` | `type` |
| `founderos_emails_total` | `result`: `sent`, `retry`, `failed`, `skipped` (SMTP off) |

## Configuration

Environment variables only: `DB_CONNECTION` (required), `RABBITMQ_URL` (required), `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`, `SMTP_HOST` (optional, e-mail off without it), `SMTP_PORT` (default 25; an invalid value stops start-up). Port: `ASPNETCORE_HTTP_PORTS=8084` (the launch profile uses 8084 too). Migrations are applied at start-up (retried for about a minute while PostgreSQL starts). `/readyz` checks the database and RabbitMQ, not SMTP.

## Run locally

```bash
docker compose up -d postgres rabbitmq mailpit   # from the repository root, after cp .env.example .env
cd services/notification
set -a; . ../../.env; set +a
export DB_CONNECTION="Host=localhost;Port=5432;Database=notification_db;Username=svc_notification;Password=svc_notification_dev"
export RABBITMQ_URL="amqp://founderos:founderos_dev@localhost:5672/"
dotnet run --project src/Notification.Api
```

Run identity-profile (8081) and the gateway (8080) the same way, register a user, then `GET /api/notifications` with the access token and open Mailpit at http://localhost:8025.

## Tests

```bash
dotnet test services/notification/Notification.slnx
```

The tests run the service in memory on SQLite with a fake SMTP transport and a fake clock. They call the event handler and the e-mail sender directly; the broker path (redelivery, dead-lettering) is tested in `Founderos.Common`.
