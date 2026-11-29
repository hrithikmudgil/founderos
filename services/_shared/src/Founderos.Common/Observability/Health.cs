using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Founderos.Common.Observability;

/// <summary>Health check tags. Checks tagged <see cref="Ready"/> run on <c>/readyz</c>; <c>/healthz</c> runs none.</summary>
public static class HealthTags
{
    /// <summary>Dependency checks for readiness (database, broker).</summary>
    public const string Ready = "ready";

    /// <summary>Time limit for one dependency check.</summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(3);
}

/// <summary>Readiness checks for dependencies.</summary>
public static class HealthCheckBuilderExtensions
{
    /// <summary>Adds a <c>database</c> readiness check that opens a connection through <typeparamref name="TContext"/>.</summary>
    public static IHealthChecksBuilder AddFounderosDatabaseCheck<TContext>(this IHealthChecksBuilder builder)
        where TContext : DbContext
        => builder.AddCheck<DatabaseHealthCheck<TContext>>("database", tags: [HealthTags.Ready]);
}

internal sealed class DatabaseHealthCheck<TContext>(TContext db) : IHealthCheck where TContext : DbContext
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(HealthTags.CheckTimeout);
            return await db.Database.CanConnectAsync(timeout.Token)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Database is unreachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database is unreachable.", ex);
        }
    }
}

/// <summary>Writes a small JSON health report without exception details.</summary>
internal static class HealthResponseWriter
{
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var body = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Description,
            }),
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(body, JsonSerializerOptions.Web));
    }
}
