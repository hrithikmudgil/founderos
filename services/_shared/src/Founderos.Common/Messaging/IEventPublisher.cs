namespace Founderos.Common.Messaging;

/// <summary>A serialized event ready to send. <see cref="Payload"/> is the envelope JSON.</summary>
public sealed record OutgoingEvent(Guid Id, string Type, string CorrelationId, string Payload);

/// <summary>
/// Sends an event to the broker and returns once the broker confirmed it. Services do not call this
/// directly: they write to <see cref="Outbox.IEventOutbox"/>, and the outbox publisher calls it.
/// </summary>
public interface IEventPublisher
{
    /// <summary>Publishes with routing key = <see cref="OutgoingEvent.Type"/>. Throws if the broker does not confirm.</summary>
    Task PublishAsync(OutgoingEvent message, CancellationToken cancellationToken);
}
