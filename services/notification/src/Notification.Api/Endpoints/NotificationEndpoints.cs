using System.Security.Claims;
using Founderos.Common.Auth;
using Notifications.Domain;

namespace Notifications.Endpoints;

/// <summary>
/// Routes under <c>/api/notifications</c>. The gateway forwards the path unchanged, so these are also the public
/// paths. Every route needs a token; a caller sees only their own notifications (tenant and user from the token).
/// </summary>
public static class NotificationEndpoints
{
    public const string Prefix = "/api/notifications";

    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Prefix).RequireAuthorization();

        group.MapGet("", async (ClaimsPrincipal user, NotificationService service, bool? unread, int? limit, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(user.GetTenantId(), user.GetUserId(), unread == true, limit, ct)));

        group.MapPatch("/{id:guid}/read", async (Guid id, ClaimsPrincipal user, NotificationService service, CancellationToken ct) =>
        {
            await service.MarkReadAsync(user.GetTenantId(), user.GetUserId(), id, ct);
            return Results.NoContent();
        });

        return app;
    }
}
