namespace Notifications.Domain;

/// <summary>Event types this service consumes (routing keys on <c>founderos.events</c>).</summary>
public static class ConsumedEvents
{
    public const string UserRegistered = "identity.user-registered.v1";
}

/// <summary>Values of <c>type</c> on a notification.</summary>
public static class NotificationTypes
{
    public const string Welcome = "welcome";
}

/// <summary>
/// <c>data</c> of <c>identity.user-registered.v1</c>
/// (contracts/events/schemas/identity.user-registered.v1.schema.json).
/// </summary>
public sealed record UserRegisteredV1(string UserId, string Email, string DisplayName, string Role);

/// <summary>One item of <c>GET /api/notifications</c>. <c>readAt</c> is null while unread.</summary>
public sealed record NotificationResponse(
    Guid Id,
    string Type,
    string Title,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);
