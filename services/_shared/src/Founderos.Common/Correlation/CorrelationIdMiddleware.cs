using Founderos.Common.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Founderos.Common.Correlation;

/// <summary>
/// Reads <c>X-Correlation-Id</c> (or creates one when missing or invalid), echoes it on the response,
/// and opens a log scope so every log line of the request carries it.
/// </summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[CorrelationId.HeaderName].ToString();
        var id = CorrelationId.IsValid(incoming) ? incoming : CorrelationId.New();

        // Downstream code (YARP in the gateway, handlers) sees the final value on the request.
        context.Request.Headers[CorrelationId.HeaderName] = id;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationId.HeaderName] = id;
            return Task.CompletedTask;
        });

        var previous = CorrelationId.Current;
        CorrelationId.Current = id;
        try
        {
            using (logger.BeginScope(new LogScope(new KeyValuePair<string, object>(CorrelationId.LogKey, id))))
            {
                await next(context);
            }
        }
        finally
        {
            CorrelationId.Current = previous;
        }
    }
}
