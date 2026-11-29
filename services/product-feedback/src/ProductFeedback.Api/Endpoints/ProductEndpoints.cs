using System.Security.Claims;
using Founderos.Common.Auth;
using Founderos.Common.Errors;
using Microsoft.AspNetCore.Mvc;
using ProductFeedback.Domain;

namespace ProductFeedback.Endpoints;

/// <summary>
/// Routes under <c>/api/products</c> and <c>/api/lookups</c>. The gateway forwards the path unchanged, so these are
/// also the public paths. Everything requires a token.
/// </summary>
public static class ProductEndpoints
{
    public const string ProductsPrefix = "/api/products";
    public const string LookupsPrefix = "/api/lookups";
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";

    private static readonly LookupsResponse AllLookups =
        new(Lookups.Categories, Lookups.TargetMarkets, Lookups.BusinessGoals, Lookups.Perspectives);

    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var lookups = app.MapGroup(LookupsPrefix).RequireAuthorization();
        lookups.MapGet("", () => Results.Ok(AllLookups));
        lookups.MapGet("/{name}", (string name) => Lookups.ByName.TryGetValue(name, out var list)
            ? Results.Ok(list)
            : throw new NotFoundException($"Unknown lookup list. Use one of: {string.Join(", ", Lookups.ByName.Keys)}."));

        var products = app.MapGroup(ProductsPrefix).RequireAuthorization();

        products.MapGet("", async (ClaimsPrincipal user, ProductService service, int? limit, int? offset, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(Caller(user).TenantId, limit, offset, ct)));

        products.MapPost("", async (
            ProductRequest? body, ClaimsPrincipal user, ProductService service, HttpContext http,
            [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, CancellationToken ct) =>
        {
            var (userId, tenantId) = Caller(user);
            var result = await service.CreateAsync(userId, tenantId, user.GetRole(), body, idempotencyKey, ct);
            if (result.Replayed) http.Response.Headers[ReplayedHeader] = "true";
            return Results.Created($"{ProductsPrefix}/{result.Product.Id}", result.Product);
        });

        products.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ProductService service, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(Caller(user).TenantId, id, ct)));

        products.MapPut("/{id:guid}", async (Guid id, ProductRequest? body, ClaimsPrincipal user, ProductService service, CancellationToken ct) =>
            Results.Ok(await service.UpdateAsync(Caller(user).TenantId, id, body, ct)));

        products.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, ProductService service, CancellationToken ct) =>
        {
            await service.DeleteAsync(Caller(user).TenantId, id, ct);
            return Results.NoContent();
        });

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
