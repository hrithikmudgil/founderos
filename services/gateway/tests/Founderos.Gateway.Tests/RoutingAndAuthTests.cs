using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Founderos.Gateway.Tests;

public sealed class RoutingAndAuthTests : IAsyncLifetime
{
    private readonly GatewayFixture _gw = new();

    public Task InitializeAsync() => _gw.InitializeAsync();
    public Task DisposeAsync() => _gw.DisposeAsync();

    public static TheoryData<string, string> RouteTable => new()
    {
        { "/api/identity/me", "identity-profile" },
        { "/api/identity/profile", "identity-profile" },
        { "/api/products", "product-feedback" },
        { "/api/products/p-1/feedback", "product-feedback" },
        { "/api/lookups/categories", "product-feedback" },
        { "/api/calculators/runway", "product-feedback" },
        { "/api/readiness/p-1", "product-feedback" },
        { "/api/ai/analyses/j-1", "ai-advisor" },
        { "/api/notifications", "notification" },
        { "/api/matching/investors", "matching-network" },
        { "/api/connections", "matching-network" },
    };

    [Theory]
    [MemberData(nameof(RouteTable))]
    public async Task Routes_each_prefix_to_its_service_with_the_path_unchanged(string path, string service)
    {
        var response = await _gw.SendAsync(HttpMethod.Get, path + "?page=2", TestConfig.Token());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echo = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal($"/{service}{path}", echo.GetProperty("path").GetString());
        Assert.Equal("?page=2", echo.GetProperty("query").GetString());
    }

    [Theory]
    [InlineData("/api/identity/register")]
    [InlineData("/api/identity/login")]
    [InlineData("/api/identity/refresh")]
    public async Task Auth_endpoints_work_without_a_token(string path)
    {
        var response = await _gw.SendAsync(HttpMethod.Post, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echo = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("/identity-profile" + path, echo.GetProperty("path").GetString());
        Assert.Equal("POST", echo.GetProperty("method").GetString());
    }

    [Theory]
    [InlineData("/api/identity/me")]
    [InlineData("/api/products")]
    [InlineData("/api/notifications")]
    [InlineData("/api/matching/investors")]
    [InlineData("/api/unknown")]
    [InlineData("/")]
    public async Task Protected_routes_and_unknown_paths_need_a_token(string path)
    {
        var response = await _gw.SendAsync(HttpMethod.Get, path);
        GatewayFixture.AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    public static TheoryData<string> BadTokens => new()
    {
        "not-a-jwt",
        TestConfig.Token(key: "some-other-signing-key-0123456789abcdef0123"),
        TestConfig.Token(issuer: "someone-else"),
        TestConfig.Token(audience: "another-app"),
        TestConfig.Token(lifetime: TimeSpan.FromMinutes(-5)),
    };

    [Theory]
    [MemberData(nameof(BadTokens))]
    public async Task Invalid_tokens_are_rejected_on_protected_routes(string token)
    {
        var response = await _gw.SendAsync(HttpMethod.Get, "/api/products", token);
        GatewayFixture.AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(BadTokens))]
    public async Task Invalid_tokens_are_rejected_even_on_anonymous_routes(string token)
    {
        var response = await _gw.SendAsync(HttpMethod.Post, "/api/identity/login", token);
        GatewayFixture.AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Unknown_api_path_with_a_valid_token_is_404()
    {
        var response = await _gw.SendAsync(HttpMethod.Get, "/api/unknown", TestConfig.Token());
        GatewayFixture.AssertProblem(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Forwards_the_token_so_services_can_validate_it_again()
    {
        var token = TestConfig.Token();
        var response = await _gw.SendAsync(HttpMethod.Get, "/api/identity/me", token);
        var echo = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Bearer " + token, echo.GetProperty("authorization").GetString());
    }

    [Fact]
    public async Task Creates_a_correlation_id_and_forwards_it_upstream()
    {
        var response = await _gw.SendAsync(HttpMethod.Get, "/api/products", TestConfig.Token());
        var header = Assert.Single(response.Headers.GetValues("X-Correlation-Id"));
        Assert.True(Guid.TryParse(header, out _));
        var echo = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(header, echo.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Propagates_an_incoming_correlation_id()
    {
        var response = await _gw.SendAsync(HttpMethod.Get, "/api/products", TestConfig.Token(),
            r => r.Headers.Add("X-Correlation-Id", "demo-123"));
        Assert.Equal("demo-123", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
        var echo = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("demo-123", echo.GetProperty("correlationId").GetString());
    }

    [Theory]
    [InlineData("/healthz")]
    [InlineData("/readyz")]
    [InlineData("/metrics")]
    public async Task Health_and_metrics_are_anonymous(string path)
    {
        var response = await _gw.SendAsync(HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Cors_preflight_from_the_web_app_is_allowed_without_a_token()
    {
        var response = await _gw.SendAsync(HttpMethod.Options, "/api/products", configure: r =>
        {
            r.Headers.Add("Origin", "http://localhost:5173");
            r.Headers.Add("Access-Control-Request-Method", "POST");
            r.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,idempotency-key");
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:5173", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Fact]
    public async Task Cors_headers_are_present_on_error_responses_for_the_web_app()
    {
        var response = await _gw.SendAsync(HttpMethod.Get, "/api/products",
            configure: r => r.Headers.Add("Origin", "http://localhost:5173"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("http://localhost:5173", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Fact]
    public async Task Cors_rejects_other_origins()
    {
        var response = await _gw.SendAsync(HttpMethod.Options, "/api/products", configure: r =>
        {
            r.Headers.Add("Origin", "http://evil.example");
            r.Headers.Add("Access-Control-Request-Method", "GET");
        });
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
