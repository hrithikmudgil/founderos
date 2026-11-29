namespace Notifications.Data;

/// <summary>An in-app notification for one user. Private data: always filtered by tenant and user.</summary>
public sealed class Notification
{
    public Guid Id { get; set; }

    /// <summary><c>tid</c> of the recipient (from the event envelope).</summary>
    public required string TenantId { get; set; }

    /// <summary><c>sub</c> of the recipient.</summary>
    public required string UserId { get; set; }

    /// <summary>Kind of notification, for example <c>welcome</c> (see <see cref="Domain.NotificationTypes"/>).</summary>
    public required string Type { get; set; }

    public required string Title { get; set; }

    public required string Body { get; set; }

    /// <summary>Id of the event that caused it; with <see cref="UserId"/> unique, so a replayed event adds nothing.</summary>
    public Guid? SourceEventId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>
/// An e-mail waiting to be sent, sent, or given up on. Written in the same transaction as the notification and
/// sent later by <see cref="Email.EmailSenderService"/>, so a broken SMTP server never loses or blocks an event.
/// </summary>
public sealed class EmailMessage
{
    public Guid Id { get; set; }

    public Guid? NotificationId { get; set; }

    public required string TenantId { get; set; }

    public required string ToAddress { get; set; }

    public string? ToName { get; set; }

    public required string Subject { get; set; }

    public required string TextBody { get; set; }

    /// <summary>One of <see cref="EmailStatus"/>.</summary>
    public required string Status { get; set; }

    public int Attempts { get; set; }

    /// <summary>Earliest time of the next send attempt (pending messages only).</summary>
    public DateTimeOffset NextAttemptAt { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }
}

/// <summary>Values of <see cref="EmailMessage.Status"/>.</summary>
public static class EmailStatus
{
    public const string Pending = "pending";
    public const string Sent = "sent";
    public const string Failed = "failed";
}
