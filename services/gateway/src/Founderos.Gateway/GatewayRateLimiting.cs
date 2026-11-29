using System.Globalization;
using System.Threading.RateLimiting;
using Founderos.Common.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Prometheus;

namespace Founderos.Gateway;

/// <summary>
/// Per-route rate limits: fixed one-minute windows, no queueing. <c>auth</c> is partitioned by client IP,
/// <c>api</c> by the token's <c>sub</c> (or client IP without a token). Rejections are 429 problem+json with
/// <c>Retry-After</c> and are counted in <c>founderos_gateway_rate_limited_total{policy}</c>.
/// </summary>
public static class GatewayRateLimiting
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private static readonly Counter Rejected = Metrics.CreateCounter(
        "founderos_gateway_rate_limited_total",
        "Requests rejected by the gateway rate limiter.",
        new CounterConfiguration { LabelNames = ["policy"] });

    public static IServiceCollection AddGatewayRateLimiting(this IServiceCollection services, GatewayOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(GatewayRoutes.Limits.Auth, ctx =>
                Partition("ip:" + ClientIp(ctx), options.AuthPerMinute));
            o.AddPolicy(GatewayRoutes.Limits.Api, ctx =>
                Partition(ctx.User.FindFirst(FounderosClaims.Subject)?.Value is { Length: > 0 } sub ? "user:" + sub : "ip:" + ClientIp(ctx), options.ApiPerMinute));
            o.OnRejected = OnRejectedAsync;
        });
    }

    private static RateLimitPartition<string> Partition(string key, int permitsPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitsPerMinute,
            Window = Window,
            QueueLimit = 0,
            AutoReplenishment = true,
        });

    private static string ClientIp(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        var policy = http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? "unknown";
        Rejected.WithLabels(policy).Inc();

        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : Window;
        http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;

        var problems = http.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too Many Requests",
                Detail = "Rate limit exceeded. Retry after the time in the Retry-After header.",
            },
        });
    }
}
