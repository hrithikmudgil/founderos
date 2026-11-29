using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Founderos.Common.Correlation;
using Founderos.Common.Events;
using Founderos.Common.Outbox;
using IdentityProfile.Domain;
using Microsoft.EntityFrameworkCore;

namespace IdentityProfile.Tests;

public sealed class ApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public ApiTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private List<OutboxMessage> Outbox(string type)
    {
        using var db = _factory.Db();
        return db.Set<OutboxMessage>().AsNoTracking().Where(m => m.Type == type).ToList();
    }

    private static JsonElement Problem(HttpResponseMessage r)
    {
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        return r.Content.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Register_returns_tokens_with_the_claims_and_creates_a_tenant()
    {
        var response = await _client.PostAsJsonAsync("/api/identity/register",
            new { email = "Asha@Example.com", password = "correct-horse-1", displayName = "Asha Verma", role = "Founder" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.Equal("Bearer", auth.TokenType);
        Assert.Equal(900, auth.ExpiresIn);
        Assert.False(string.IsNullOrEmpty(auth.RefreshToken));
        Assert.Equal("Founder", auth.User.Role);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(auth.AccessToken);
        Assert.Equal(auth.User.UserId.ToString(), jwt.Claims.Single(c => c.Type == "sub").Value);
        Assert.Equal(auth.User.TenantId.ToString(), jwt.Claims.Single(c => c.Type == "tid").Value);
        Assert.Equal("Founder", jwt.Claims.Single(c => c.Type == "role").Value);
        Assert.Equal("founderos", jwt.Issuer);
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);

        using var db = _factory.Db();
        Assert.True(await db.Tenants.AnyAsync(t => t.Id == auth.User.TenantId));
        var user = await db.Users.SingleAsync();
        Assert.Equal("asha@example.com", user.NormalizedEmail);
        Assert.NotEqual("correct-horse-1", user.PasswordHash);
        var stored = await db.RefreshTokens.SingleAsync();
        Assert.NotEqual(auth.RefreshToken, stored.TokenHash);
    }

    [Fact]
    public async Task Register_stages_user_registered_event_with_the_correlation_id()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/identity/register")
        {
            Content = JsonContent.Create(new { email = "a@example.com", password = "correct-horse-1", displayName = "Asha", role = "Mentor" }),
        };
        request.Headers.Add(CorrelationId.HeaderName, "corr-register-1");
        var response = await _client.SendAsync(request);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;

        var message = Assert.Single(Outbox(IdentityEvents.UserRegistered));
        Assert.Null(message.PublishedAt);
        var envelope = EventEnvelope.Parse(System.Text.Encoding.UTF8.GetBytes(message.Payload));
        Assert.Equal("identity-profile", envelope.Producer);
        Assert.Equal("corr-register-1", envelope.CorrelationId);
        Assert.Equal(auth.User.TenantId.ToString(), envelope.TenantId);
        var data = envelope.GetData<UserRegisteredV1>();
        Assert.Equal(new UserRegisteredV1(auth.User.UserId.ToString(), "a@example.com", "Asha", "Mentor"), data);
        ContractTests.AssertMatchesSchema(IdentityEvents.UserRegistered, envelope.Data);
    }

    [Fact]
    public async Task Duplicate_email_is_409_case_insensitively()
    {
        await _client.RegisterAsync("dup@example.com");
        var response = await _client.PostAsJsonAsync("/api/identity/register",
            new { email = "DUP@example.com", password = "correct-horse-1", displayName = "Other", role = "Investor" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(409, Problem(response).GetProperty("status").GetInt32());
        Assert.Single(Outbox(IdentityEvents.UserRegistered));
    }

    [Fact]
    public async Task Invalid_registration_is_400_with_errors()
    {
        var response = await _client.PostAsJsonAsync("/api/identity/register",
            new { email = "nope", password = "x", displayName = "", role = "Admin" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = Problem(response).GetProperty("errors");
        foreach (var field in new[] { "email", "password", "displayName", "role" })
        {
            Assert.True(errors.TryGetProperty(field, out _), field);
        }
    }

    [Fact]
    public async Task Malformed_json_is_400_problem()
    {
        var response = await _client.PostAsync("/api/identity/register",
            new StringContent("{not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Problem(response);
    }

    [Fact]
    public async Task Login_succeeds_with_the_right_password_only()
    {
        await _client.RegisterAsync("login@example.com", password: "correct-horse-1");

        var ok = await _client.PostAsJsonAsync("/api/identity/login", new { email = " LOGIN@example.com", password = "correct-horse-1" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var auth = (await ok.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.Equal("login@example.com", auth.User.Email);

        var wrong = await _client.PostAsJsonAsync("/api/identity/login", new { email = "login@example.com", password = "wrong-password" });
        var unknown = await _client.PostAsJsonAsync("/api/identity/login", new { email = "nobody@example.com", password = "correct-horse-1" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        // Same message either way: the API does not reveal which e-mails exist.
        Assert.Equal(Problem(wrong).GetProperty("detail").GetString(), Problem(unknown).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_a_reused_token_revokes_the_family()
    {
        var first = await _client.RegisterAsync("refresh@example.com");

        var r1 = await _client.PostAsJsonAsync("/api/identity/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        var second = (await r1.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(first.User.UserId, second.User.UserId);

        // Reusing the first (now revoked) token fails and also revokes the second one.
        var reuse = await _client.PostAsJsonAsync("/api/identity/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        var afterTheft = await _client.PostAsJsonAsync("/api/identity/refresh", new { refreshToken = second.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterTheft.StatusCode);

        var garbage = await _client.PostAsJsonAsync("/api/identity/refresh", new { refreshToken = "garbage" });
        Assert.Equal(HttpStatusCode.Unauthorized, garbage.StatusCode);
    }

    [Fact]
    public async Task Me_requires_a_valid_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/identity/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.WithToken("not-a-jwt").GetAsync("/api/identity/me")).StatusCode);
    }

    [Fact]
    public async Task Me_returns_the_current_user()
    {
        var auth = await _client.RegisterAsync("me@example.com", role: "Investor");
        var me = (await _client.WithToken(auth.AccessToken).GetFromJsonAsync<MeResponse>("/api/identity/me"))!;
        Assert.Equal(auth.User, me);
    }

    [Fact]
    public async Task New_user_has_an_empty_profile()
    {
        var auth = await _client.RegisterAsync("empty@example.com");
        var profile = (await _client.WithToken(auth.AccessToken).GetFromJsonAsync<ProfileResponse>("/api/identity/profile"))!;
        Assert.Equal("Founder", profile.Role);
        Assert.Equal("Asha Verma", profile.DisplayName);
        Assert.Equal(0, profile.Completeness);
        Assert.NotNull(profile.Founder);
        Assert.Null(profile.Investor);
    }

    [Fact]
    public async Task Founder_updates_profile_and_profile_updated_is_staged()
    {
        var auth = await _client.RegisterAsync("founder@example.com");
        _client.WithToken(auth.AccessToken);

        var response = await _client.PutAsJsonAsync("/api/identity/profile", new
        {
            displayName = "Asha V.",
            city = "Rohtak",
            bio = "Soil sensors for small farms.",
            founder = new
            {
                startupName = "AgriSense", sector = "AgriTech", stage = "MVP", teamSize = 4,
                offers = new[] { "IoT hardware" }, asks = new[] { "Backend development", "GST compliance" },
            },
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ProfileResponse>())!;
        Assert.Equal(100, updated.Completeness);
        Assert.Equal("mvp", updated.Founder!.Stage);
        Assert.Equal("Asha V.", updated.DisplayName);

        var again = (await _client.GetFromJsonAsync<ProfileResponse>("/api/identity/profile"))!;
        Assert.Equal(updated.Founder.Asks, again.Founder!.Asks);
        Assert.Equal("Asha V.", (await _client.GetFromJsonAsync<MeResponse>("/api/identity/me"))!.DisplayName);

        var message = Assert.Single(Outbox(IdentityEvents.ProfileUpdated));
        var envelope = EventEnvelope.Parse(System.Text.Encoding.UTF8.GetBytes(message.Payload));
        Assert.Equal(auth.User.TenantId.ToString(), envelope.TenantId);
        var data = envelope.GetData<ProfileUpdatedV1>();
        Assert.Equal(auth.User.UserId.ToString(), data.UserId);
        Assert.Equal("AgriSense", data.StartupName);
        Assert.Equal(["Backend development", "GST compliance"], data.Asks);
        Assert.Equal(100, data.Completeness);
        Assert.DoesNotContain("founder@example.com", message.Payload, StringComparison.OrdinalIgnoreCase);
        ContractTests.AssertMatchesSchema(IdentityEvents.ProfileUpdated, envelope.Data);
    }

    [Fact]
    public async Task Investor_profile_round_trips_and_founder_fields_are_rejected()
    {
        var auth = await _client.RegisterAsync("investor@example.com", role: "Investor", displayName: "Ravi Angel");
        _client.WithToken(auth.AccessToken);

        var bad = await _client.PutAsJsonAsync("/api/identity/profile", new { founder = new { startupName = "X" } });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.True(Problem(bad).GetProperty("errors").TryGetProperty("founder", out _));

        var ok = await _client.PutAsJsonAsync("/api/identity/profile", new
        {
            city = "Mumbai",
            investor = new
            {
                sectors = new[] { "FinTech", "AgriTech" }, stages = new[] { "seed", "series-a" },
                ticketMin = 2_500_000, ticketMax = 20_000_000, geographies = new[] { "India" },
            },
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var profile = (await ok.Content.ReadFromJsonAsync<ProfileResponse>())!;
        Assert.Null(profile.Founder);
        Assert.Equal(20_000_000, profile.Investor!.TicketMax);
        Assert.Equal(83, profile.Completeness); // 5 of 6: no bio

        var data = EventEnvelope.Parse(System.Text.Encoding.UTF8.GetBytes(Assert.Single(Outbox(IdentityEvents.ProfileUpdated)).Payload));
        ContractTests.AssertMatchesSchema(IdentityEvents.ProfileUpdated, data.Data);
    }

    [Fact]
    public async Task Profile_requires_authentication()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/identity/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PutAsJsonAsync("/api/identity/profile", new { city = "X" })).StatusCode);
    }

    [Fact]
    public async Task Health_endpoints_are_anonymous()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/healthz")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/metrics")).StatusCode);
    }
}
