using System.Text.Json;
using Founderos.Common.Events;
using Founderos.Common.Messaging;
using Notifications.Domain;

namespace Notifications.Handlers;

/// <summary>
/// <c>identity.user-registered.v1</c>: a welcome notification and a welcome e-mail. Does not call
/// <c>SaveChanges</c>; the shared consumer commits the rows together with the <c>processed_events</c> mark.
/// </summary>
public sealed class UserRegisteredHandler(Notifier notifier) : TypedEventHandler<UserRegisteredV1>
{
    protected override async Task HandleAsync(EventEnvelope envelope, UserRegisteredV1 data, CancellationToken ct)
    {
        // Without a user or tenant nobody could ever read the notification: reject, so it is dead-lettered.
        if (string.IsNullOrWhiteSpace(data.UserId))
        {
            throw new JsonException($"Event {envelope.Id} has no userId.");
        }
        if (string.IsNullOrWhiteSpace(envelope.TenantId))
        {
            throw new JsonException($"Event {envelope.Id} has no tenantId.");
        }

        var content = WelcomeMessage.For(data.DisplayName, data.Role);
        var recipient = new Recipient(envelope.TenantId, data.UserId, data.Email, WelcomeMessage.CleanName(data.DisplayName));
        await notifier.NotifyAsync(recipient, NotificationTypes.Welcome, content, envelope.Id, ct);
    }
}
