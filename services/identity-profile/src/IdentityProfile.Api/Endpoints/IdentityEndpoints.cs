using System.Security.Claims;
using Founderos.Common.Auth;
using Founderos.Common.Errors;
using IdentityProfile.Domain;

namespace IdentityProfile.Endpoints;

/// <summary>
/// Routes under <c>/api/identity</c>. The gateway forwards the path unchanged, so these are also the public paths.
/// </summary>
public static class IdentityEndpoints
{
    public const string Prefix = "/api/identity";

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup(Prefix);

        api.MapPost("/register", async (RegisterRequest body, AccountService accounts, CancellationToken ct) =>
        {
            var result = await accounts.RegisterAsync(body, ct);
            return Results.Created($"{Prefix}/me", result);
        });

        api.MapPost("/login", async (LoginRequest body, AccountService accounts, CancellationToken ct) =>
            Results.Ok(await accounts.LoginAsync(body, ct)));

        api.MapPost("/refresh", async (RefreshRequest body, AccountService accounts, CancellationToken ct) =>
            Results.Ok(await accounts.RefreshAsync(body, ct)));

        api.MapGet("/me", async (ClaimsPrincipal user, AccountService accounts, CancellationToken ct) =>
        {
            var (userId, tenantId) = Caller(user);
            return Results.Ok(await accounts.GetMeAsync(userId, tenantId, ct));
        }).RequireAuthorization();

        api.MapGet("/profile", async (ClaimsPrincipal user, ProfileService profiles, CancellationToken ct) =>
        {
            var (userId, tenantId) = Caller(user);
            return Results.Ok(await profiles.GetAsync(userId, tenantId, ct));
        }).RequireAuthorization();

        api.MapPut("/profile", async (UpdateProfileRequest body, ClaimsPrincipal user, ProfileService profiles, CancellationToken ct) =>
        {
            var (userId, tenantId) = Caller(user);
            return Results.Ok(await profiles.UpdateAsync(userId, tenantId, body, ct));
        }).RequireAuthorization();

        return app;
    }

    private static (Guid UserId, Guid TenantId) Caller(ClaimsPrincipal user)
    {
        if (Guid.TryParse(user.GetUserId(), out var userId) && Guid.TryParse(user.GetTenantId(), out var tenantId))
        {
            return (userId, tenantId);
        }
        throw new AppException(StatusCodes.Status401Unauthorized, "Unauthorized", "The token has an invalid 'sub' or 'tid' claim.");
    }
}
