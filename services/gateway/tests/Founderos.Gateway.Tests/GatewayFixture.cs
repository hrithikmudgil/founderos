using System.Net;
using System.Net.Http.Headers;
using Founderos.Common.Auth;
using Founderos.Common.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Founderos.Gateway.Tests;

internal static class TestConfig
{
    public const string Issuer = "founderos";
    public const string Audience = "founderos-web";
    public const string SigningKey = "test-only-signing-key-0123456789abcdef0123";

    public static Dictionary<string, string?> Values(string upstreamBase) => new()
    {
        [EnvNames.JwtIssuer] = Issuer,
        [EnvNames.JwtAudience] = Audience,
        [EnvNames.JwtSigningKey] = SigningKey,
        // Each cluster points at the same echo server under its own path, so the echo shows which cluster served it.
        [GatewayOptions.Env.IdentityUrl] = upstreamBase + "/identity-profile",
        [GatewayOptions.Env.ProductUrl] = upstreamBase + "/product-feedback",
        [GatewayOptions.Env.AiUrl] = upstreamBase + "/ai-advisor",
        [GatewayOptions.Env.NotificationUrl] = upstreamBase + "/notification",
        [GatewayOptions.Env.MatchingUrl] = upstreamBase + "/matching-network",
    };

    public static string Token(string key = SigningKey, string issuer = Issuer, string audience = Audience,
        string userId = "user-1", TimeSpan? lifetime = null)
    {
        var settings = FounderosSettings.Load(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [EnvNames.JwtIssuer] = issuer,
            [EnvNames.JwtAudience] = audience,
            [EnvNames.JwtSigningKey] = key,
        }).Build(), "test");
        return new JwtTokenIssuer(settings).CreateAccessToken(userId, Roles.Founder, "tenant-1", lifetime);
    }
}

/// <summary>
/// A real HTTP echo server (YARP needs a socket) plus the gateway on a test server.
/// The echo answers with the path it received and selected request headers.
/// </summary>
public sealed class GatewayFixture : IAsyncLifetime
{
    private WebApplication _upstream = null!;
    private WebApplication _gateway = null!;

    public HttpClient Client { get; private set; } = null!;

    /// <summary>Extra configuration applied to the gateway (for example lower rate limits).</summary>
    public Dictionary<string, string?> Overrides { get; } = [];

    public async Task InitializeAsync()
    {
        var up = WebApplication.CreateBuilder();
        up.Logging.ClearProviders();
        up.WebHost.UseUrls("http://127.0.0.1:0");
        _upstream = up.Build();
        _upstream.Map("/{**path}", (HttpContext ctx) => Results.Json(new
        {
            path = ctx.Request.Path.Value,
            query = ctx.Request.QueryString.Value,
            method = ctx.Request.Method,
            correlationId = ctx.Request.Headers["X-Correlation-Id"].ToString(),
            authorization = ctx.Request.Headers.Authorization.ToString(),
        }));
        await _upstream.StartAsync();
        var address = _upstream.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
            .Addresses.First().TrimEnd('/');

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        foreach (var (k, v) in TestConfig.Values(address)) builder.Configuration[k] = v;
        foreach (var (k, v) in Overrides) builder.Configuration[k] = v;
        builder.ConfigureGateway();
        _gateway = builder.Build();
        _gateway.UseGateway();
        await _gateway.StartAsync();
        Client = _gateway.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await _gateway.DisposeAsync();
        await _upstream.DisposeAsync();
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token = null,
        Action<HttpRequestMessage>? configure = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (method == HttpMethod.Post) request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        configure?.Invoke(request);
        return await Client.SendAsync(request);
    }

    public static void AssertProblem(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
