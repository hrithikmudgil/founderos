using Founderos.Common.Events;
using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Founderos.Common.Messaging;

/// <summary>What happened to a consumed event.</summary>
public enum DispatchResult
{
    /// <summary>The handler ran and its changes were committed.</summary>
    Handled,
    /// <summary>The event id was already processed; nothing ran.</summary>
    Duplicate,
    /// <summary>No handler is registered for the event type.</summary>
    Ignored,
}

/// <summary>Event types handled by one consumer queue, and the handler type for each.</summary>
public sealed class ConsumerBuilder
{
    internal Dictionary<string, Type> Handlers { get; } = new(StringComparer.Ordinal);

    internal IServiceCollection Services { get; }

    internal ConsumerBuilder(IServiceCollection services) => Services = services;

    /// <summary>Routes <paramref name="eventType"/> to <typeparamref name="THandler"/> (registered as scoped).</summary>
    public ConsumerBuilder On<THandler>(string eventType) where THandler : class, IEventHandler
    {
        EventEnvelope.EnsureValidType(eventType);
        if (!Handlers.TryAdd(eventType, typeof(THandler)))
        {
            throw new InvalidOperationException($"A handler for '{eventType}' is already registered.");
        }
        Services.AddScoped<THandler>();
        return this;
    }
}

/// <summary>
/// Runs the handler and records the event id in <c>processed_events</c> in one database transaction,
/// so a redelivered event is detected and skipped (idempotent consumer).
/// </summary>
internal sealed class EventDispatcher<TContext>(
    IServiceScopeFactory scopes,
    IReadOnlyDictionary<string, Type> handlers,
    TimeProvider time,
    ILogger logger)
    where TContext : DbContext
{
    public IReadOnlyCollection<string> EventTypes => handlers.Keys.ToArray();

    public async Task<DispatchResult> DispatchAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (!handlers.TryGetValue(envelope.Type, out var handlerType)) return DispatchResult.Ignored;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var strategy = db.Database.CreateExecutionStrategy();

        try
        {
            return await strategy.ExecuteAsync(async ct =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync(ct);

                if (await IsProcessedAsync(db, envelope.Id, ct)) return DispatchResult.Duplicate;

                var handler = (IEventHandler)scope.ServiceProvider.GetRequiredService(handlerType);
                await handler.HandleAsync(envelope, ct);

                db.Set<ProcessedEvent>().Add(new ProcessedEvent
                {
                    EventId = envelope.Id,
                    Type = envelope.Type,
                    ProcessedAt = time.GetUtcNow(),
                });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return DispatchResult.Handled;
            }, cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            // Another consumer instance may have committed the same event id in the meantime.
            db.ChangeTracker.Clear();
            if (await IsProcessedAsync(db, envelope.Id, cancellationToken))
            {
                logger.LogInformation(ex, "Event {EventId} was processed concurrently; treating as duplicate", envelope.Id);
                return DispatchResult.Duplicate;
            }
            throw;
        }
    }

    private static Task<bool> IsProcessedAsync(TContext db, Guid eventId, CancellationToken ct) =>
        db.Set<ProcessedEvent>().AsNoTracking().AnyAsync(p => p.EventId == eventId, ct);
}
