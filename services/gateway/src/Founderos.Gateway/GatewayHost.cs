using Founderos.Common.Correlation;
using Founderos.Common.Hosting;
using Microsoft.AspNetCore.Authorization;
using Yarp.ReverseProxy.Configuration;

namespace Founderos.Gateway;

/// <summary>
/// Builds the gateway pipeline. Kept apart from <c>Program</c> so tests run the same code on a test server.
/// </summary>
public static class GatewayHost
{
    /// <summary>The CORS policy name.</summary>
    public const string CorsPolicy = "web";

    /// <summary>Registers settings, JWT, CORS, rate limits and YARP with the in-code route table.</summary>
    public static GatewayOptions ConfigureGateway(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddFounderosDefaults("gateway");          // JWT_*, JSON logs, problem+json, health, metrics
        var options = GatewayOptions.Load(builder.Configuration);
        builder.Services.AddSingleton(options);

        // Fail closed: anything not explicitly anonymous (YARP "anonymous" routes, /healthz, /readyz, /metrics)
        // needs a valid token, including paths that match no route.
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        builder.Services.AddCors(o => o.AddPolicy(CorsPolicy, p => p
            .WithOrigins([.. options.CorsOrigins])
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            .WithHeaders("Authorization", "Content-Type", CorrelationId.HeaderName, "Idempotency-Key")
            .WithExposedHeaders(CorrelationId.HeaderName, "Retry-After", "Location")
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));

        builder.Services.AddGatewayRateLimiting(options);

        builder.Services.AddReverseProxy()
            .LoadFromMemory([.. GatewayRoutes.Routes()], [.. GatewayRoutes.Clusters(options)]);
        return options;
    }

    /// <summary>
    /// Middleware order: CORS (answers preflight before auth), shared defaults (correlation id, problem+json,
    /// routing, metrics, authentication, authorization, health endpoints), invalid-token rejection, rate limiter,
    /// then the proxy.
    /// </summary>
    public static WebApplication UseGateway(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseCors(CorsPolicy);
        app.UseFounderosDefaults();
        app.UseMiddleware<RejectInvalidTokenMiddleware>();
        app.UseRateLimiter();
        app.MapReverseProxy();
        return app;
    }
}
