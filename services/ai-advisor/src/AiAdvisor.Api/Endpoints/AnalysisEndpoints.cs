using System.Security.Claims;
using AiAdvisor.Domain;
using AiAdvisor.Jobs;
using Founderos.Common.Auth;
using Founderos.Common.Errors;
using Microsoft.AspNetCore.Mvc;

namespace AiAdvisor.Endpoints;

/// <summary>
/// Routes under <c>/api/ai</c>. The gateway forwards the path unchanged, so these are also the public paths.
/// Every route needs a token.
/// </summary>
public static class AnalysisEndpoints
{
    public const string AnalysesPrefix = "/api/ai/analyses";
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";

    public static IEndpointRouteBuilder MapAnalysisEndpoints(this IEndpointRouteBuilder app)
    {
        var analyses = app.MapGroup(AnalysesPrefix).RequireAuthorization();

        // 202 + job (queued, or already completed from the cache) in the async modes; 200 + finished job in sync mode.
        analyses.MapPost("", async (
            AnalysisRequest? body, ClaimsPrincipal user, AnalysisService service, AiOptions options, HttpContext http,
            [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey, CancellationToken ct) =>
        {
            var (userId, tenantId) = Caller(user);
            var result = await service.CreateAsync(userId, tenantId, user.GetRole(), body, idempotencyKey, ct);
            if (result.Replayed) http.Response.Headers[ReplayedHeader] = "true";
            var location = $"{AnalysesPrefix}/{result.Job.Id}";
            http.Response.Headers.Location = location;
            return options.IsSync ? Results.Ok(result.Job) : Results.Accepted(location, result.Job);
        });

        analyses.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, AnalysisService service, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(Caller(user).TenantId, id, ct)));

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
