using Microsoft.Extensions.Configuration;

namespace Founderos.Gateway.Tests;

public sealed class GatewayOptionsTests
{
    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Loads_upstreams_and_defaults()
    {
        var options = GatewayOptions.Load(Config(TestConfig.Values("http://localhost:9000")));
        Assert.Equal(5, options.Upstreams.Count);
        Assert.Equal(new Uri("http://localhost:9000/notification"), options.Upstreams[GatewayRoutes.Notification]);
        Assert.Equal(["http://localhost:5173"], options.CorsOrigins);
        Assert.Equal(GatewayOptions.DefaultAuthPerMinute, options.AuthPerMinute);
        Assert.Equal(GatewayOptions.DefaultApiPerMinute, options.ApiPerMinute);
    }

    [Fact]
    public void Names_every_missing_or_invalid_variable()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GatewayOptions.Load(Config(new()
        {
            [GatewayOptions.Env.IdentityUrl] = "not a url",
            [GatewayOptions.Env.CorsOrigins] = "*",
            [GatewayOptions.Env.RateLimitApiPerMinute] = "0",
        })));
        foreach (var name in new[] { "IDENTITY_URL", "PRODUCT_URL", "AI_URL", "NOTIFICATION_URL", "MATCHING_URL", "CORS_ORIGINS", "RATE_LIMIT_API_PER_MINUTE" })
        {
            Assert.Contains(name, ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Reads_several_cors_origins()
    {
        var values = TestConfig.Values("http://localhost:9000");
        values[GatewayOptions.Env.CorsOrigins] = "http://localhost:5173, https://founderos.example";
        Assert.Equal(["http://localhost:5173", "https://founderos.example"], GatewayOptions.Load(Config(values)).CorsOrigins);
    }

    [Fact]
    public void Route_table_covers_every_public_prefix_once()
    {
        var routes = GatewayRoutes.Routes();
        Assert.Equal(routes.Count, routes.Select(r => r.RouteId).Distinct().Count());
        Assert.All(routes.Where(r => r.AuthorizationPolicy == GatewayRoutes.Auth.Anonymous),
            r => Assert.Equal(GatewayRoutes.Limits.Auth, r.RateLimiterPolicy));
        Assert.Equal(3, routes.Count(r => r.AuthorizationPolicy == GatewayRoutes.Auth.Anonymous));
    }
}
