using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Founderos.Common.Events;

/// <summary>
/// The envelope of every event on <c>founderos.events</c>; matches
/// <c>contracts/events/envelope.schema.json</c>. The routing key equals <see cref="Type"/>.
/// </summary>
public sealed partial record EventEnvelope
{
    /// <summary>Unique per event; consumers de-duplicate on it.</summary>
    [JsonPropertyName("id")]
    public required Guid Id { get; init; }

    /// <summary><c>&lt;producer&gt;.&lt;event-name&gt;.v&lt;major&gt;</c>, for example <c>identity.user-registered.v1</c>.</summary>
    [JsonPropertyName("type")]
    public required string Type { get; init; }

    /// <summary>When the change happened (UTC).</summary>
    [JsonPropertyName("occurredAt")]
    public required DateTimeOffset OccurredAt { get; init; }

    /// <summary>Producing service, for example <c>identity-profile</c>.</summary>
    [JsonPropertyName("producer")]
    public required string Producer { get; init; }

    /// <summary>Correlation id of the request that caused the event.</summary>
    [JsonPropertyName("correlationId")]
    public required string CorrelationId { get; init; }

    /// <summary>Tenant of the data; null for tenant-independent events. Always serialized (as null if absent).</summary>
    [JsonPropertyName("tenantId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? TenantId { get; init; }

    /// <summary>Event-specific payload (a JSON object).</summary>
    [JsonPropertyName("data")]
    public required JsonElement Data { get; init; }

    /// <summary>Creates an envelope with a new id. <paramref name="data"/> is serialized with <see cref="EventJson.Options"/>.</summary>
    public static EventEnvelope Create<T>(
        string type, string producer, string correlationId, string? tenantId, T data, DateTimeOffset occurredAt)
    {
        EnsureValidType(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(producer);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);

        var element = JsonSerializer.SerializeToElement(data, EventJson.Options);
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Event data must serialize to a JSON object.", nameof(data));
        }

        return new EventEnvelope
        {
            Id = Guid.NewGuid(),
            Type = type,
            OccurredAt = occurredAt.ToUniversalTime(),
            Producer = producer,
            CorrelationId = correlationId,
            TenantId = tenantId,
            Data = element,
        };
    }

    /// <summary>Deserializes <see cref="Data"/> into <typeparamref name="T"/>.</summary>
    public T GetData<T>() =>
        Data.Deserialize<T>(EventJson.Options)
        ?? throw new JsonException($"Event {Id} ({Type}) has empty data.");

    /// <summary>Serializes the envelope to JSON (the message body).</summary>
    public string ToJson() => JsonSerializer.Serialize(this, EventJson.Options);

    /// <summary>
    /// Parses and checks a message body. Throws <see cref="JsonException"/> if it is not a valid envelope.
    /// </summary>
    public static EventEnvelope Parse(ReadOnlySpan<byte> utf8Json)
    {
        var envelope = JsonSerializer.Deserialize<EventEnvelope>(utf8Json, EventJson.Options)
            ?? throw new JsonException("Empty event body.");
        if (envelope.Id == Guid.Empty) throw new JsonException("Event id is empty.");
        if (!IsValidType(envelope.Type)) throw new JsonException($"Event type '{envelope.Type}' is not valid.");
        if (string.IsNullOrWhiteSpace(envelope.Producer)) throw new JsonException("Event producer is empty.");
        if (envelope.Data.ValueKind != JsonValueKind.Object) throw new JsonException("Event data is not an object.");
        return envelope;
    }

    /// <summary>True when <paramref name="type"/> follows <c>&lt;producer&gt;.&lt;name&gt;.v&lt;N&gt;</c>.</summary>
    public static bool IsValidType(string? type) => type is not null && TypePattern().IsMatch(type);

    internal static void EnsureValidType(string type)
    {
        if (!IsValidType(type))
        {
            throw new ArgumentException($"Event type '{type}' must look like <producer>.<event-name>.v<major>.", nameof(type));
        }
    }

    // Same pattern as envelope.schema.json.
    [GeneratedRegex("^[a-z][a-z0-9-]*\\.[a-z][a-z0-9-]*\\.v[0-9]+$")]
    private static partial Regex TypePattern();
}

/// <summary>JSON settings for events: camelCase web defaults; nulls inside data are omitted.</summary>
public static class EventJson
{
    /// <summary>Serializer options used for envelopes and event data.</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
