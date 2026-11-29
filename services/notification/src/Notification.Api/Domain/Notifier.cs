using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Notifications.Data;
using Notifications.Email;

namespace Notifications.Domain;

/// <summary>Who receives a notification. <see cref="Email"/> is optional; without it only the in-app item is created.</summary>
public sealed record Recipient(string TenantId, string UserId, string? Email = null, string? Name = null);

/// <summary>
/// Stages an in-app notification and, when e-mail is on and the address is valid, a queued e-mail, in the caller's
/// unit of work. Event handlers use it and let the consumer commit both with the inbox row.
/// </summary>
public sealed class Notifier(NotificationDb db, EmailOptions emailOptions, TimeProvider time, ILogger<Notifier> logger)
{
    /// <summary>
    /// Returns false (and adds nothing) if this event already produced a notification for this user. The inbox
    /// normally prevents that; this check also covers a replay under a new inbox, for example after a restore.
    /// </summary>
    public async Task<bool> NotifyAsync(
        Recipient to, string type, MessageContent content, Guid sourceEventId, CancellationToken ct)
    {
        if (await db.Notifications.AnyAsync(n => n.SourceEventId == sourceEventId && n.UserId == to.UserId, ct))
        {
            logger.LogInformation("Event {EventId} already notified user {UserId}; skipping", sourceEventId, to.UserId);
            return false;
        }

        var now = time.GetUtcNow();
        var notification = new Notification
        {
            Id = Guid.CreateVersion7(now),
            TenantId = to.TenantId,
            UserId = to.UserId,
            Type = type,
            Title = content.Title,
            Body = content.Body,
            SourceEventId = sourceEventId,
            CreatedAt = now,
        };
        db.Notifications.Add(notification);
        NotificationMetrics.Created.WithLabels(type).Inc();

        if (!emailOptions.Enabled)
        {
            NotificationMetrics.Emails.WithLabels("skipped").Inc();
        }
        else if (to.Email is not null && MailAddress.TryCreate(to.Email.Trim(), out var address))
        {
            db.EmailMessages.Add(new EmailMessage
            {
                Id = Guid.CreateVersion7(now),
                NotificationId = notification.Id,
                TenantId = to.TenantId,
                ToAddress = address.Address,
                ToName = to.Name,
                Subject = content.EmailSubject,
                TextBody = content.EmailText,
                Status = EmailStatus.Pending,
                NextAttemptAt = now,
                CreatedAt = now,
            });
        }
        else if (to.Email is not null)
        {
            logger.LogWarning("Notification {NotificationId} has an invalid e-mail address; no e-mail queued", notification.Id);
        }

        return true;
    }
}
