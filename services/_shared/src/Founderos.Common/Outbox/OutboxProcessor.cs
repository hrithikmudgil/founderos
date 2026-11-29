using Founderos.Common.Messaging;
using Founderos.Common.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Founderos.Common.Outbox;

/// <summary>Result of one outbox pass.</summary>
public readonly record struct OutboxBatchResult(int Published, int Failed);

/// <summary>
/// Publishes pending outbox rows in <c>occurred_at</c> order. Stops at the first failure so order is kept
/// and the broker is not hammered. A crash between publish and save re-sends the message later, which is
/// why delivery is at-least-once and consumers de-duplicate.
/// </summary>
internal sealed class OutboxProcessor<TContext>(
    IServiceScopeFactory scopes,
    IEventPublisher publisher,
    IOptions<MessagingOptions> options,
    TimeProvider time,
    ILogger<OutboxProcessor<TContext>> logger)
    where TContext : DbContext
{
    private const int MaxErrorLength = 2000;

    public async Task<OutboxBatchResult> PublishPendingAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();

        var batch = await db.Set<OutboxMessage>()
            .Where(m => m.PublishedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(options.Value.OutboxBatchSize)
            .ToListAsync(cancellationToken);
        if (batch.Count == 0) return new OutboxBatchResult(0, 0);

        int published = 0, failed = 0;
        foreach (var message in batch)
        {
            try
            {
                await publisher.PublishAsync(
                    new OutgoingEvent(message.Id, message.Type, message.CorrelationId, message.Payload), cancellationToken);
                message.PublishedAt = time.GetUtcNow();
                published++;
                FounderosMetrics.OutboxPublished.WithLabels(message.Type).Inc();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > MaxErrorLength ? ex.Message[..MaxErrorLength] : ex.Message;
                failed++;
                FounderosMetrics.OutboxFailures.Inc();
                logger.LogWarning(ex, "Publishing outbox message {EventId} ({EventType}) failed, attempt {Attempt}",
                    message.Id, message.Type, message.Attempts);
                break;
            }
        }

        // Record progress even if the host is stopping, so confirmed messages are not re-sent needlessly.
        await db.SaveChangesAsync(CancellationToken.None);
        return new OutboxBatchResult(published, failed);
    }
}
