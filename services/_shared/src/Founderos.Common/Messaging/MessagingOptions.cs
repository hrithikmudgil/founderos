namespace Founderos.Common.Messaging;

/// <summary>Broker and outbox settings. Defaults follow CLAUDE.md; services rarely need to change them.</summary>
public sealed class MessagingOptions
{
    /// <summary>Topic exchange for all events.</summary>
    public string Exchange { get; set; } = "founderos.events";

    /// <summary>Exchange that receives messages a consumer gave up on (one <c>&lt;queue&gt;.dlq</c> per consumer queue).</summary>
    public string DeadLetterExchange { get; set; } = "founderos.events.dlx";

    /// <summary>How often the outbox publisher looks for pending messages when idle.</summary>
    public TimeSpan OutboxPollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Maximum messages per outbox batch.</summary>
    public int OutboxBatchSize { get; set; } = 50;

    /// <summary>Unacknowledged messages a consumer may hold at once.</summary>
    public ushort ConsumerPrefetch { get; set; } = 16;
}
