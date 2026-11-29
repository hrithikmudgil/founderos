using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Founderos.Gateway;

/// <summary>
/// Fail closed: a request that carries an <c>Authorization</c> header whose token did not validate is rejected
/// with 401, even on anonymous routes (login, register, refresh). Protected routes already reject it through the
/// authorization policy; this covers the anonymous ones so a bad token never reaches a service.
/// </summary>
internal sealed class RejectInvalidTokenMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problems)
    {
        if (context.Request.Headers.ContainsKey(HeaderNames.Authorization)
            && context.User.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            await problems.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Unauthorized",
                    Detail = "The bearer token is missing, malformed, expired or not signed by FounderOS.",
                },
            });
            return;
        }

        await next(context);
    }
}
