using Founderos.Common.Errors;
using Microsoft.EntityFrameworkCore;
using Notifications.Data;

namespace Notifications.Domain;

/// <summary>Reads and updates the caller's notifications. Every query filters by tenant and user.</summary>
public sealed class NotificationService(NotificationDb db, TimeProvider time)
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    /// <summary>Newest first; <paramref name="unreadOnly"/> keeps only notifications with no <c>readAt</c>.</summary>
    public async Task<IReadOnlyList<NotificationResponse>> ListAsync(
        string tenantId, string userId, bool unreadOnly, int? limit, CancellationToken ct)
    {
        var take = limit ?? DefaultLimit;
        if (take is < 1 or > MaxLimit)
        {
            throw new ValidationException("limit", $"limit must be between 1 and {MaxLimit}.");
        }

        var query = db.Notifications.AsNoTracking().Where(n => n.TenantId == tenantId && n.UserId == userId);
        if (unreadOnly) query = query.Where(n => n.ReadAt == null);

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Take(take)
            .Select(n => new NotificationResponse(n.Id, n.Type, n.Title, n.Body, n.CreatedAt, n.ReadAt))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Sets <c>readAt</c> once; marking an already read notification again keeps the first time.
    /// Someone else's notification answers 404, so ids do not leak.
    /// </summary>
    public async Task MarkReadAsync(string tenantId, string userId, Guid id, CancellationToken ct)
    {
        var notification = await db.Notifications
            .SingleOrDefaultAsync(n => n.Id == id && n.TenantId == tenantId && n.UserId == userId, ct)
            ?? throw new NotFoundException($"Notification {id} was not found.");

        if (notification.ReadAt is null)
        {
            notification.ReadAt = time.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }
    }
}
