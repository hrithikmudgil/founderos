using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Founderos.Common.Auth;
using Founderos.Common.Correlation;
using Founderos.Common.Errors;
using Founderos.Common.Hosting;
using Founderos.Common.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Founderos.Common.Tests;

public sealed class WebPipelineTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private static bool _ready = true;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        foreach (var (k, v) in TestSettings.Values()) builder.Configuration[k] = v;

        builder.AddFounderosDefaults("test-service");
        builder.Services.AddHealthChecks().AddCheck("fake-db",
            () => _ready ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("down"), tags: [HealthTags.Ready]);

        _app = builder.Build();
        _app.UseFounderosDefaults();
        _app.MapGet("/ok", () => Results.Ok(new { correlationId = CorrelationId.Current }));
        _app.MapGet("/boom", (Func<IResult>)(() => throw new InvalidOperationException("secret internal detail")));
        _app.MapGet("/missing", (Func<IResult>)(() => throw new NotFoundException("Product p-1 was not found.")));
        _app.MapGet("/invalid", (Func<IResult>)(() => throw new ValidationException("name", "Name is required.")));
        _app.MapGet("/me", (HttpContext ctx) => Results.Ok(new
        {
            sub = ctx.User.GetUserId(),
            tid = ctx.User.GetTenantId(),
            role = ctx.User.GetRole(),
            isFounder = ctx.User.IsInRole(Roles.Founder),
        })).RequireAuthorization();

        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Creates_a_correlation_id_when_missing()
    {
        var response = await _client.GetAsync("/ok");
        var header = Assert.Single(response.Headers.GetValues(CorrelationId.HeaderName));
        Assert.True(Guid.TryParse(header, out _));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(header, body.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Keeps_a_valid_incoming_correlation_id()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ok");
        request.Headers.Add(CorrelationId.HeaderName, "abc-123");
        var response = await _client.SendAsync(request);
        Assert.Equal("abc-123", Assert.Single(response.Headers.GetValues(CorrelationId.HeaderName)));
    }

    [Fact]
    public async Task Replaces_an_invalid_incoming_correlation_id()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ok");
        request.Headers.TryAddWithoutValidation(CorrelationId.HeaderName, "bad id with spaces");
        var response = await _client.SendAsync(request);
        var header = Assert.Single(response.Headers.GetValues(CorrelationId.HeaderName));
        Assert.True(Guid.TryParse(header, out _));
    }

    [Fact]
    public async Task Unhandled_exception_is_a_500_problem_without_internals()
    {
        var response = await _client.GetAsync("/boom");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret internal detail", text);
        var body = JsonDocument.Parse(text).RootElement;
        Assert.Equal(500, body.GetProperty("status").GetInt32());
        Assert.Equal(response.Headers.GetValues(CorrelationId.HeaderName).Single(), body.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task App_exception_keeps_its_status_and_detail()
    {
        var response = await _client.GetAsync("/missing");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Product p-1 was not found.", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Validation_exception_is_a_400_with_errors()
    {
        var response = await _client.GetAsync("/invalid");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Name is required.", body.GetProperty("errors").GetProperty("name")[0].GetString());
    }

    [Fact]
    public async Task Unknown_route_is_a_404_problem()
    {
        var response = await _client.GetAsync("/nope");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Health_metrics_and_readiness()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/healthz")).StatusCode);

        _ready = true;
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/readyz")).StatusCode);
        _ready = false;
        var notReady = await _client.GetAsync("/readyz");
        _ready = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, notReady.StatusCode);
        Assert.Contains("fake-db", await notReady.Content.ReadAsStringAsync());

        await _client.GetAsync("/ok");
        var metrics = await _client.GetStringAsync("/metrics");
        Assert.Contains("http_requests_received_total", metrics);
    }

    [Fact]
    public async Task Valid_token_is_accepted_and_claims_are_read()
    {
        var token = new JwtTokenIssuer(TestSettings.Settings()).CreateAccessToken("u-1", Roles.Founder, "t-1");
        var body = await GetMe(token);
        Assert.Equal(HttpStatusCode.OK, body.Status);
        Assert.Equal("u-1", body.Json.GetProperty("sub").GetString());
        Assert.Equal("t-1", body.Json.GetProperty("tid").GetString());
        Assert.Equal("Founder", body.Json.GetProperty("role").GetString());
        Assert.True(body.Json.GetProperty("isFounder").GetBoolean());
    }

    [Fact]
    public async Task Missing_token_is_401_problem()
    {
        var response = await _client.GetAsync("/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var other = TestSettings.Settings(key: "another-key-that-is-long-enough-0123456789");
        var token = new JwtTokenIssuer(other).CreateAccessToken("u-1", Roles.Founder, "t-1");
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMe(token)).Status);
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        var past = new FixedTime(DateTimeOffset.UtcNow.AddHours(-1));
        var token = new JwtTokenIssuer(TestSettings.Settings(), past).CreateAccessToken("u-1", Roles.Founder, "t-1");
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMe(token)).Status);
    }

    private async Task<(HttpStatusCode Status, JsonElement Json)> GetMe(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(request);
        var json = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<JsonElement>() : default;
        return (response.StatusCode, json);
    }
}

public class CorrelationIdHandlerTests
{
    private sealed class Capture : HttpMessageHandler
    {
        public string? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen = request.Headers.TryGetValues(CorrelationId.HeaderName, out var v) ? v.Single() : null;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    [Fact]
    public async Task Outgoing_requests_carry_the_current_id()
    {
        var capture = new Capture();
        using var client = new HttpClient(new CorrelationIdHandler { InnerHandler = capture });
        CorrelationId.Current = "flow-42";
        try
        {
            await client.GetAsync("http://example.invalid/");
        }
        finally
        {
            CorrelationId.Current = null;
        }
        Assert.Equal("flow-42", capture.Seen);
    }
}
