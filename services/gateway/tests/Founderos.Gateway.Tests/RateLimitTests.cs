using System.Net;

namespace Founderos.Gateway.Tests;

public sealed class RateLimitTests : IAsyncLifetime
{
    private readonly GatewayFixture _gw = new();

    public Task InitializeAsync()
    {
        _gw.Overrides[GatewayOptions.Env.RateLimitAuthPerMinute] = "3";
        _gw.Overrides[GatewayOptions.Env.RateLimitApiPerMinute] = "5";
        return _gw.InitializeAsync();
    }

    public Task DisposeAsync() => _gw.DisposeAsync();

    [Fact]
    public async Task Auth_endpoints_have_a_strict_limit_with_retry_after()
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await _gw.SendAsync(HttpMethod.Post, "/api/identity/login")).StatusCode);
        }

        var limited = await _gw.SendAsync(HttpMethod.Post, "/api/identity/login");
        GatewayFixture.AssertProblem(limited, HttpStatusCode.TooManyRequests);
        Assert.True(int.Parse(Assert.Single(limited.Headers.GetValues("Retry-After")), System.Globalization.CultureInfo.InvariantCulture) >= 1);

        // The API routes have their own, separate budget.
        Assert.Equal(HttpStatusCode.OK, (await _gw.SendAsync(HttpMethod.Get, "/api/products", TestConfig.Token())).StatusCode);

        var metrics = await (await _gw.SendAsync(HttpMethod.Get, "/metrics")).Content.ReadAsStringAsync();
        Assert.Contains("founderos_gateway_rate_limited_total{policy=\"auth\"}", metrics, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Api_limit_is_per_user()
    {
        var alice = TestConfig.Token(userId: "alice");
        var bob = TestConfig.Token(userId: "bob");
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await _gw.SendAsync(HttpMethod.Get, "/api/products", alice)).StatusCode);
        }

        GatewayFixture.AssertProblem(await _gw.SendAsync(HttpMethod.Get, "/api/notifications", alice), HttpStatusCode.TooManyRequests);
        Assert.Equal(HttpStatusCode.OK, (await _gw.SendAsync(HttpMethod.Get, "/api/products", bob)).StatusCode);
    }
}
