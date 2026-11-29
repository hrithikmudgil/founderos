using Founderos.Common.Auth;
using Founderos.Common.Configuration;
using Founderos.Common.Correlation;
using Founderos.Common.Errors;
using Founderos.Common.Observability;
using Founderos.Common.Outbox;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Prometheus;

namespace Founderos.Common.Hosting;

/// <summary>
/// The two calls every FounderOS .NET service makes:
/// <code>
/// var settings = builder.AddFounderosDefaults("notification");
/// var app = builder.Build();
/// app.UseFounderosDefaults();
/// </code>
/// </summary>
public static class FounderosHostingExtensions
{
    /// <summary>
    /// Loads <see cref="FounderosSettings"/> from the environment (fails fast if invalid) and registers JSON
    /// console logging with scopes, problem+json errors, health checks, JWT bearer authentication and the
    /// correlation-id handler for outgoing HTTP calls.
    /// </summary>
    public static FounderosSettings AddFounderosDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var settings = FounderosSettings.Load(builder.Configuration, serviceName);
        var services = builder.Services;

        services.AddSingleton(settings);
        services.TryAddSingleton(new ServiceIdentity(serviceName));
        services.TryAddSingleton(TimeProvider.System);

        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(o =>
        {
            o.IncludeScopes = true;
            o.UseUtcTimestamp = true;
            o.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
        });
        builder.Logging.Configure(o => o.ActivityTrackingOptions = ActivityTrackingOptions.None);

        services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
        {
            ctx.ProblemDetails.Instance ??= ctx.HttpContext.Request.Path;
            var id = CorrelationId.Current ?? ctx.HttpContext.Request.Headers[CorrelationId.HeaderName].ToString();
            if (!string.IsNullOrEmpty(id)) ctx.ProblemDetails.Extensions["correlationId"] = id;
        });
        services.AddExceptionHandler<ProblemExceptionHandler>();

        services.AddHealthChecks();
        services.AddFounderosJwt(settings);
        services.AddTransient<CorrelationIdHandler>();
        return settings;
    }

    /// <summary>
    /// Adds the middleware in the right order (correlation id, problem+json, routing, HTTP metrics,
    /// authentication, authorization) and maps <c>/healthz</c>, <c>/readyz</c> and <c>/metrics</c> (anonymous).
    /// </summary>
    public static WebApplication UseFounderosDefaults(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseHttpMetrics();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthChecks("/healthz", new HealthCheckOptions
        {
            Predicate = _ => false, // liveness: the process answers
            ResponseWriter = HealthResponseWriter.WriteAsync,
        }).AllowAnonymous();
        app.MapHealthChecks("/readyz", new HealthCheckOptions
        {
            Predicate = c => c.Tags.Contains(HealthTags.Ready),
            ResponseWriter = HealthResponseWriter.WriteAsync,
        }).AllowAnonymous();
        app.MapMetrics("/metrics").AllowAnonymous();
        return app;
    }

    /// <summary>Adds <c>X-Correlation-Id</c> propagation to a named or typed <see cref="HttpClient"/>.</summary>
    public static IHttpClientBuilder AddCorrelationId(this IHttpClientBuilder builder) =>
        builder.AddHttpMessageHandler<CorrelationIdHandler>();
}
