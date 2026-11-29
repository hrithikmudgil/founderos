using System.Text.Json;
using Founderos.Common.Events;
using ProductFeedback.Domain;

namespace ProductFeedback.Tests;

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

    [Fact]
    public void Committed_example_matches_its_schema_and_record()
    {
        var envelope = EventEnvelope.Parse(File.ReadAllBytes(Path.Combine(ContractsDir, "examples", $"{ProductEvents.ProductCreated}.json")));
        Assert.Equal(ProductEvents.ProductCreated, envelope.Type);
        Assert.Equal("product-feedback", envelope.Producer);
        AssertMatchesSchema(ProductEvents.ProductCreated, envelope.Data);

        var data = envelope.GetData<ProductCreatedV1>();
        Assert.Equal(data.Category, Lookups.Match(Lookups.Categories, data.Category));
        Assert.Equal(data.TargetMarket, Lookups.Match(Lookups.TargetMarkets, data.TargetMarket));
        Assert.All(data.Goals, g => Assert.Equal(g, Lookups.Match(Lookups.BusinessGoals, g)));
    }

    [Fact]
    public void Schema_lists_the_current_lookup_codes()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractsDir, "schemas", $"{ProductEvents.ProductCreated}.schema.json")));
        var props = schema.RootElement.GetProperty("properties");
        static List<string> Codes(JsonElement e) => [.. e.EnumerateArray().Select(x => x.GetString()!)];

        Assert.Equal(Lookups.Categories.Select(c => c.Code), Codes(props.GetProperty("category").GetProperty("examples")));
        Assert.Equal(Lookups.TargetMarkets.Select(c => c.Code), Codes(props.GetProperty("targetMarket").GetProperty("examples")));
        Assert.Equal(Lookups.BusinessGoals.Select(c => c.Code), Codes(props.GetProperty("goals").GetProperty("examples")[0]));
    }
}
