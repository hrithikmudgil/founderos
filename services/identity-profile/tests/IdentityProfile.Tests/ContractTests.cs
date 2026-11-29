using System.Text.Json;
using Founderos.Common.Events;
using IdentityProfile.Domain;

namespace IdentityProfile.Tests;

/// <summary>
/// Light check of event data against the committed JSON Schemas in contracts/events/schemas: every required
/// property is present and no property is outside the schema (the schemas forbid additional properties).
/// </summary>
public class ContractTests
{
    private static readonly string ContractsDir = Path.Combine(AppContext.BaseDirectory, "contracts");

    internal static void AssertMatchesSchema(string eventType, JsonElement data)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractsDir, "schemas", $"{eventType}.schema.json")));
        var required = schema.RootElement.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToHashSet();
        var allowed = schema.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet();
        var actual = data.EnumerateObject().Select(p => p.Name).ToHashSet();

        Assert.Subset(actual, required);
        Assert.Subset(allowed, actual);
    }

    [Theory]
    [InlineData(IdentityEvents.UserRegistered)]
    [InlineData(IdentityEvents.ProfileUpdated)]
    public void Committed_example_matches_its_schema(string eventType)
    {
        var envelope = EventEnvelope.Parse(File.ReadAllBytes(Path.Combine(ContractsDir, "examples", $"{eventType}.json")));
        Assert.Equal(eventType, envelope.Type);
        AssertMatchesSchema(eventType, envelope.Data);
    }

    [Fact]
    public void Profile_updated_example_deserialises_into_the_event_record()
    {
        var envelope = EventEnvelope.Parse(File.ReadAllBytes(Path.Combine(ContractsDir, "examples", $"{IdentityEvents.ProfileUpdated}.json")));
        var data = envelope.GetData<ProfileUpdatedV1>();
        Assert.Equal("mvp", data.Stage);
        Assert.Contains(data.Stage, ProfileRules.AllowedStages);
    }

    [Fact]
    public void Schema_stage_list_matches_the_service()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractsDir, "schemas", $"{IdentityEvents.ProfileUpdated}.schema.json")));
        var stages = schema.RootElement.GetProperty("$defs").GetProperty("stage").GetProperty("enum")
            .EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(ProfileRules.AllowedStages, stages);
    }
}
