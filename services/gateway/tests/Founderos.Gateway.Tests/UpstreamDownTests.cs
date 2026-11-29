using System.Net;

namespace Founderos.Gateway.Tests;

public sealed class UpstreamDownTests : IAsyncLifetime
{
    private readonly GatewayFixture _gw = new();

    public Task InitializeAsync()
    {
        // Port 1 on loopback refuses connections.
        _gw.Overrides[GatewayOptions.Env.NotificationUrl] = "http://127.0.0.1:1";
        return _gw.InitializeAsync();
    }

    public Task DisposeAsync() => _gw.DisposeAsync();

    [Fact]
    public async Task A_stopped_service_gives_502_problem_json_and_others_keep_working()
    {
        var down = await _gw.SendAsync(HttpMethod.Get, "/api/notifications", TestConfig.Token());
        GatewayFixture.AssertProblem(down, HttpStatusCode.BadGateway);
        Assert.True(down.Headers.Contains("X-Correlation-Id"));

        var up = await _gw.SendAsync(HttpMethod.Get, "/api/products", TestConfig.Token());
        Assert.Equal(HttpStatusCode.OK, up.StatusCode);
    }
}
