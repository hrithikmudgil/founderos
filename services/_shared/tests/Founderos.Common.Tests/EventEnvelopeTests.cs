using System.Text.Json;
using Founderos.Common.Events;

namespace Founderos.Common.Tests;

public class EventEnvelopeTests
{
    private static readonly string ContractsDir = Path.Combine(AppContext.BaseDirectory, "contracts");

    private sealed record UserRegistered(string UserId, string Email, string DisplayName, string Role);

    [Fact]
    public void Serialized_envelope_has_exactly_the_schema_properties()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractsDir, "envelope.schema.json")));
        var required = schema.RootElement.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToHashSet();
        var allowed = schema.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet();

        var envelope = EventEnvelope.Create("identity.user-registered.v1", "identity-profile", "corr-1", tenantId: null,
            new UserRegistered("u-1", "a@example.com", "Asha", "Founder"), DateTimeOffset.UtcNow);
        using var json = JsonDocument.Parse(envelope.ToJson());
        var actual = json.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();

        Assert.Subset(actual, required);
        Assert.Subset(allowed, actual);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("tenantId").ValueKind);
        Assert.Equal("u-1", json.RootElement.GetProperty("data").GetProperty("userId").GetString());
    }

    [Fact]
    public void Type_pattern_matches_the_schema_pattern()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractsDir, "envelope.schema.json")));
        var pattern = schema.RootElement.GetProperty("properties").GetProperty("type").GetProperty("pattern").GetString()!;
        string[] samples = ["identity.user-registered.v1", "ai.analysis-completed.v12", "Identity.x.v1", "a.b", "a.b.v", "a.b.c.v1", "a-.b.v1"];
        foreach (var s in samples)
        {
            Assert.Equal(System.Text.RegularExpressions.Regex.IsMatch(s, pattern), EventEnvelope.IsValidType(s));
        }
    }

    [Fact]
    public void Every_contract_example_parses_and_round_trips()
    {
        var files = Directory.GetFiles(Path.Combine(ContractsDir, "examples"), "*.json");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            var envelope = EventEnvelope.Parse(bytes);
            Assert.Equal(Path.GetFileNameWithoutExtension(file), envelope.Type);

            var again = EventEnvelope.Parse(System.Text.Encoding.UTF8.GetBytes(envelope.ToJson()));
            Assert.Equal(envelope.Id, again.Id);
            Assert.Equal(envelope.OccurredAt, again.OccurredAt);
            Assert.Equal(envelope.TenantId, again.TenantId);
            Assert.True(JsonElement.DeepEquals(envelope.Data, again.Data));
        }
    }

    [Fact]
    public void Typed_data_can_be_read_back()
    {
        var bytes = File.ReadAllBytes(Path.Combine(ContractsDir, "examples", "identity.user-registered.v1.json"));
        var data = EventEnvelope.Parse(bytes).GetData<UserRegistered>();
        Assert.Equal("Founder", data.Role);
        Assert.Equal("founder@example.com", data.Email);
    }

    [Theory]
    [InlineData("UserRegistered")]
    [InlineData("identity.user-registered")]
    [InlineData("identity.user_registered.v1")]
    public void Create_rejects_bad_types(string type) =>
        Assert.Throws<ArgumentException>(() =>
            EventEnvelope.Create(type, "p", "c", null, new { x = 1 }, DateTimeOffset.UtcNow));

    [Fact]
    public void Create_rejects_non_object_data() =>
        Assert.Throws<ArgumentException>(() =>
            EventEnvelope.Create("a.b.v1", "p", "c", null, 42, DateTimeOffset.UtcNow));

    [Fact]
    public void Create_stores_utc_time()
    {
        var local = new DateTimeOffset(2026, 11, 29, 15, 30, 0, TimeSpan.FromHours(5.5));
        var envelope = EventEnvelope.Create("a.b.v1", "p", "c", "t-1", new { x = 1 }, local);
        Assert.Equal(TimeSpan.Zero, envelope.OccurredAt.Offset);
        Assert.Equal(local, envelope.OccurredAt);
    }

    [Theory]
    [InlineData("""{"id":"00000000-0000-0000-0000-000000000000","type":"a.b.v1","occurredAt":"2026-11-24T10:30:00Z","producer":"p","correlationId":"c","data":{}}""")]
    [InlineData("""{"id":"3f2b8c1e-5a7d-4e0a-9b6c-1d2e3f4a5b6c","type":"bad","occurredAt":"2026-11-24T10:30:00Z","producer":"p","correlationId":"c","data":{}}""")]
    [InlineData("""{"id":"3f2b8c1e-5a7d-4e0a-9b6c-1d2e3f4a5b6c","type":"a.b.v1","occurredAt":"2026-11-24T10:30:00Z","producer":"p","correlationId":"c","data":[]}""")]
    [InlineData("""{"id":"3f2b8c1e-5a7d-4e0a-9b6c-1d2e3f4a5b6c","type":"a.b.v1"}""")]
    [InlineData("not json")]
    public void Parse_rejects_invalid_envelopes(string body) =>
        Assert.ThrowsAny<JsonException>(() => EventEnvelope.Parse(System.Text.Encoding.UTF8.GetBytes(body)));
}
