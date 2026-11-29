using Founderos.Common.Correlation;
using Founderos.Common.Events;
using Microsoft.EntityFrameworkCore;

namespace Founderos.Common.Outbox;

/// <summary>
/// Adds events to the outbox of the current unit of work. Nothing is written until the caller saves the
/// <see cref="DbContext"/>, so the event commits (or rolls back) together with the state change.
/// </summary>
public interface IEventOutbox
{
    /// <summary>
    /// Stages an event. The correlation id is taken from the current request or event.
    /// Call <c>SaveChangesAsync</c> on the same <see cref="DbContext"/> afterwards.
    /// </summary>
    EventEnvelope Enqueue<T>(string type, T data, string? tenantId);
}

/// <summary>EF Core implementation of <see cref="IEventOutbox"/> for the service's <typeparamref name="TContext"/>.</summary>
internal sealed class EfEventOutbox<TContext>(TContext db, ServiceIdentity service, TimeProvider time) : IEventOutbox
    where TContext : DbContext
{
    public EventEnvelope Enqueue<T>(string type, T data, string? tenantId)
    {
        var envelope = EventEnvelope.Create(
            type, service.Name, CorrelationId.Current ?? CorrelationId.New(), tenantId, data, time.GetUtcNow());

        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = envelope.Id,
            Type = envelope.Type,
            Payload = envelope.ToJson(),
            CorrelationId = envelope.CorrelationId,
            OccurredAt = envelope.OccurredAt,
        });
        return envelope;
    }
}

/// <summary>The name of the running service (event <c>producer</c>).</summary>
public sealed record ServiceIdentity(string Name);
