# notification (.NET), port 8084

Turns events into in-app notifications and e-mails. Database `notification_db`, role `svc_notification`.

**Endpoints** (through the gateway under `/api/notifications`):

| Method and path | Purpose |
|---|---|
| `GET /` | the caller's notifications (`?unread=true` to filter) |
| `PATCH /{id}/read` | mark one as read |

**Consumes:** `identity.user-registered.v1` (welcome), `network.connection-requested.v1`, `network.connection-accepted.v1`, `feedback.added.v1`, `ai.analysis-completed.v1`. Idempotent: the same event id never creates two notifications.

**E-mail:** SMTP via `SMTP_HOST` and `SMTP_PORT` (`mailpit` and `1025` in dev; messages appear at http://localhost:8025).

**Backlog:** A-05 (welcome notification and e-mail), B-04 (connection events).
