# Founderos.Common (shared .NET library)

Plumbing shared by every FounderOS .NET service (gateway, identity-profile, product-feedback, ai-advisor,
notification), so each service only writes its own domain code. Target: `net10.0`. Backlog item A-01.

```
services/_shared/
  Founderos.Common.slnx
  src/Founderos.Common/          the library
  tests/Founderos.Common.Tests/  xUnit tests
```

Reference it from a service project:

```xml
<ProjectReference Include="..\..\_shared\src\Founderos.Common\Founderos.Common.csproj" />
```

(adjust the relative path to where the service's `.csproj` lives).

## What is in it

| Area | Public API | Behaviour |
|---|---|---|
| Configuration | `FounderosSettings.Load`, `EnvNames` | Reads `DB_CONNECTION`, `REDIS_URL`, `RABBITMQ_URL`, `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY` from the environment. Fails at start-up, naming every missing variable; the signing key must be at least 32 characters |
| Experiment toggles | `config.GetMode(name, allowed, default)`, `ExperimentModes.*` | Validates `CACHE_MODE`, `READINESS_MODE`, `RESILIENCE_MODE`, `AI_PIPELINE_MODE` and exports the active value as `founderos_mode{toggle,mode} 1` on `/metrics` |
| Errors | `AppException`, `NotFoundException`, `ConflictException`, `ForbiddenException`, `ValidationException` | Every error is RFC 7807 `application/problem+json` with `correlationId` and `traceId`. Validation is 400 with an `errors` object. Unknown exceptions are 500 without internal details |
| Correlation id | `CorrelationId.Current`, `AddCorrelationId()` on an `IHttpClientBuilder` | Reads `X-Correlation-Id` (creates a UUID if missing or invalid), echoes it on the response, puts it in every log line, the event envelope and outgoing HTTP calls |
| Logging | (part of `AddFounderosDefaults`) | JSON to stdout, UTC timestamps, scopes included (`CorrelationId`, and `EventId`/`EventType` in consumers) |
| Health and metrics | `HealthTags.Ready`, `AddFounderosDatabaseCheck<TContext>()` | `/healthz` liveness (no dependency checks), `/readyz` runs checks tagged `ready` (database, `rabbitmq`), `/metrics` Prometheus with HTTP request metrics |
| Auth | `AddFounderosJwt`, `JwtTokenIssuer`, `FounderosClaims`, `Roles`, `User.GetUserId()/GetTenantId()/GetRole()` | HS256 only; issuer, audience, lifetime and signature validated; 30 s clock skew; claims `sub`, `role`, `tid` kept as-is (no inbound mapping) |
| Events | `EventEnvelope`, `EventJson.Options` | Matches `contracts/events/envelope.schema.json` (tests check it against the schema and the examples) |
| Outbox | `modelBuilder.AddOutbox()`, `IEventOutbox.Enqueue` | Event row saved in the same `SaveChanges` as the state change; a background publisher sends pending rows in order with publisher confirms and marks them published |
| Consumer | `modelBuilder.AddInbox()`, `IEventHandler`, `TypedEventHandler<TData>`, `AddConsumer<TContext>(queue, c => c.On<THandler>(type))` | Durable queue per service bound to the event types. Handler changes and the `processed_events` row commit in one transaction, so a redelivered event id is skipped. A failure is requeued once, then dead-lettered to `<queue>.dlq`. Invalid bodies go straight to the dead-letter queue |

## Using it in a service

```csharp
using Founderos.Common.Hosting;
using Founderos.Common.Messaging;
using Founderos.Common.Observability;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.AddFounderosDefaults("notification");   // logging, problem+json, JWT, health

builder.Services.AddDbContext<NotificationDb>(o => o.UseNpgsql(settings.DbConnection));
builder.Services.AddHealthChecks().AddFounderosDatabaseCheck<NotificationDb>();

builder.Services.AddFounderosMessaging(settings)                // RABBITMQ_URL, readiness check
    .AddOutbox<NotificationDb>()                                // only if the service publishes
    .AddConsumer<NotificationDb>("notification", c => c
        .On<UserRegisteredHandler>("identity.user-registered.v1"));

var app = builder.Build();
app.UseFounderosDefaults();                                    // middleware + /healthz /readyz /metrics
app.MapGet("/api/notifications", ...).RequireAuthorization();
app.Run();
```

In the service's `DbContext`:

```csharp
protected override void OnModelCreating(ModelBuilder b)
{
    b.AddOutbox();   // producers: table outbox_messages
    b.AddInbox();    // consumers: table processed_events
    // ... the service's own entities
}
```

then add a migration as usual; the two tables become part of the service's own database.

Publishing an event (inside the request that changes state):

```csharp
db.Users.Add(user);
outbox.Enqueue("identity.user-registered.v1", new { userId, email, displayName, role }, tenantId);
await db.SaveChangesAsync();   // the user and the event commit together
```

Handling an event (do not call `SaveChanges`; the consumer commits together with the inbox row):

```csharp
public sealed class UserRegisteredHandler(NotificationDb db) : TypedEventHandler<UserRegistered>
{
    protected override Task HandleAsync(EventEnvelope e, UserRegistered data, CancellationToken ct)
    {
        db.Notifications.Add(Notification.Welcome(data.UserId, e.TenantId));
        return Task.CompletedTask;
    }
}
```

## Delivery guarantees and limits

- At-least-once. A crash between the broker confirm and marking the row published re-sends the message;
  consumers de-duplicate by event id.
- Side effects outside the consumer's database (for example sending an e-mail) can repeat after a crash
  in the middle of a handler. Keep them after the database write, or make them idempotent.
- With several replicas of one producer, two publishers can pick the same pending row; that is another
  duplicate, handled the same way. No row locking (`FOR UPDATE SKIP LOCKED`) yet.
- Published outbox rows are kept; no clean-up job yet.
- Ordering is per outbox and per queue only; consumers must not assume a global order.

## Commands

```bash
dotnet build services/_shared/Founderos.Common.slnx
dotnet test services/_shared/Founderos.Common.slnx
```

Broker integration tests (outbox to RabbitMQ to idempotent consumer, dead-lettering) are skipped unless
`FOUNDEROS_TEST_RABBITMQ_URL` is set:

```bash
docker compose up -d rabbitmq
FOUNDEROS_TEST_RABBITMQ_URL=amqp://founderos:founderos_dev@localhost:5672/ dotnet test services/_shared/Founderos.Common.slnx
```
