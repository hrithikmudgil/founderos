namespace Founderos.Common.Outbox;

/// <summary>
/// A row in the <c>outbox_messages</c> table. Written in the same transaction as the state change;
/// the outbox publisher sends it to the broker and sets <see cref="PublishedAt"/>.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>Event id (also the message id on the broker).</summary>
    public Guid Id { get; set; }

    /// <summary>Event type, used as the routing key.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>The serialized envelope, sent as the message body without changes.</summary>
    public string Payload { get; set; } = string.Empty;

    /// <summary>Correlation id, copied to the message properties.</summary>
    public string CorrelationId { get; set; } = string.Empty;

    /// <summary>When the event occurred; messages are published in this order.</summary>
    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>When the broker confirmed the message; null while pending.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>Failed publish attempts so far.</summary>
    public int Attempts { get; set; }

    /// <summary>Last publish error (truncated), for diagnosis.</summary>
    public string? LastError { get; set; }
}

/// <summary>
/// A row in the <c>processed_events</c> table (the inbox). Its primary key makes event handling idempotent:
/// the same event id is handled at most once per consumer database.
/// </summary>
public sealed class ProcessedEvent
{
    /// <summary>Event id.</summary>
    public Guid EventId { get; set; }

    /// <summary>Event type.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>When the handler committed.</summary>
    public DateTimeOffset ProcessedAt { get; set; }
}
