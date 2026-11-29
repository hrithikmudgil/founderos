using Founderos.Common.Events;

namespace Founderos.Common.Messaging;

/// <summary>
/// Handles one event type. Resolved per message from a new DI scope, so it shares the scoped
/// <c>DbContext</c> with the inbox: database changes saved by the consumer commit together with the
/// "processed" mark. Do not call <c>SaveChanges</c> yourself; the consumer does it.
/// Side effects outside the database (e-mail) can repeat if the process crashes before the commit.
/// </summary>
public interface IEventHandler
{
    /// <summary>Handles the event. Throw to have it redelivered once and then dead-lettered.</summary>
    Task HandleAsync(EventEnvelope envelope, CancellationToken cancellationToken);
}

/// <summary>Convenience base class that deserializes <c>data</c> into <typeparamref name="TData"/>.</summary>
public abstract class TypedEventHandler<TData> : IEventHandler
{
    /// <inheritdoc />
    public Task HandleAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        return HandleAsync(envelope, envelope.GetData<TData>(), cancellationToken);
    }

    /// <summary>Handles the event with typed data.</summary>
    protected abstract Task HandleAsync(EventEnvelope envelope, TData data, CancellationToken cancellationToken);
}
