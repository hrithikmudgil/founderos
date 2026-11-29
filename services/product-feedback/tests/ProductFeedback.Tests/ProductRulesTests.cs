using Founderos.Common.Errors;
using ProductFeedback.Data;
using ProductFeedback.Domain;

namespace ProductFeedback.Tests;

public class ProductRulesTests
{
    private static ProductRequest Valid(
        string? name = "AgriSense", string? category = "agritech", string? targetMarket = "rural",
        IReadOnlyList<string>? goals = null, string? websiteUrl = null, string? tagline = null, string? description = null) =>
        new(name, tagline, description, category, targetMarket, goals ?? ["validate-idea"], websiteUrl);

    private static IDictionary<string, string[]> Errors(ProductRequest? request) =>
        Assert.Throws<ValidationException>(() => ProductRules.Validate(request)).Errors;

    [Fact]
    public void Valid_request_is_normalised()
    {
        var v = ProductRules.Validate(Valid(
            name: "  Agri   Sense ", category: " AgriTech ", targetMarket: "B2B-SMB",
            goals: ["Raise-Funding", "raise-funding", "grow-revenue"], websiteUrl: " https://agrisense.example/ ",
            tagline: "  ", description: "  Line one.\n\nLine two.  "));

        Assert.Equal("Agri Sense", v.Name);
        Assert.Null(v.Tagline);
        Assert.Equal("Line one.\n\nLine two.", v.Description);
        Assert.Equal("agritech", v.Category);
        Assert.Equal("b2b-smb", v.TargetMarket);
        Assert.Equal(["raise-funding", "grow-revenue"], v.Goals);
        Assert.Equal("https://agrisense.example/", v.WebsiteUrl);
    }

    [Fact]
    public void Missing_required_fields_are_reported_together()
    {
        var errors = Errors(new ProductRequest(null, null, null, null, " ", null, null));
        Assert.Equal(3, errors.Count);
        Assert.Contains("name", errors.Keys);
        Assert.Contains("category", errors.Keys);
        Assert.Contains("targetMarket", errors.Keys);
    }

    [Fact]
    public void Goals_are_optional()
    {
        Assert.Empty(ProductRules.Validate(Valid(goals: [])).Goals);
        Assert.Empty(ProductRules.Validate(Valid() with { Goals = null }).Goals);
    }

    [Fact]
    public void Unknown_codes_are_rejected_with_the_field_and_index()
    {
        var errors = Errors(Valid(category: "crypto", targetMarket: "martians", goals: ["grow-revenue", "world-domination"]));
        Assert.Contains("category", errors.Keys);
        Assert.Contains("targetMarket", errors.Keys);
        Assert.Contains("goals[1]", errors.Keys);
        Assert.DoesNotContain("goals[0]", errors.Keys);
    }

    [Fact]
    public void At_most_five_distinct_goals()
    {
        var six = Lookups.BusinessGoals.Take(6).Select(g => g.Code).ToList();
        Assert.Contains("goals", Errors(Valid(goals: six)).Keys);
        Assert.Equal(5, ProductRules.Validate(Valid(goals: [.. six.Take(5), .. six.Take(5)])).Goals.Count);
    }

    [Theory]
    [InlineData("agrisense.example")]
    [InlineData("ftp://agrisense.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/relative/path")]
    public void Website_must_be_an_absolute_http_url(string url)
    {
        Assert.Contains("websiteUrl", Errors(Valid(websiteUrl: url)).Keys);
    }

    [Fact]
    public void Length_limits_are_enforced()
    {
        var errors = Errors(Valid(
            name: new string('n', ProductRules.MaxName + 1),
            tagline: new string('t', ProductRules.MaxTagline + 1),
            description: new string('d', ProductRules.MaxDescription + 1)));
        Assert.Contains("name", errors.Keys);
        Assert.Contains("tagline", errors.Keys);
        Assert.Contains("description", errors.Keys);
        ProductRules.Validate(Valid(name: new string('n', ProductRules.MaxName)));
    }

    [Fact]
    public void Null_body_is_a_validation_error()
    {
        Assert.Contains("body", Errors(null).Keys);
    }

    [Fact]
    public void Apply_replaces_every_field_and_truncates_to_microseconds()
    {
        var product = new Product { Tagline = "old", WebsiteUrl = "https://old.example", Goals = ["reduce-costs"] };
        var now = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero).AddTicks(1234567);
        ProductRules.Apply(ProductRules.Validate(Valid(goals: ["grow-revenue"])), product, now);

        Assert.Equal("AgriSense", product.Name);
        Assert.Null(product.Tagline);
        Assert.Null(product.WebsiteUrl);
        Assert.Equal(["grow-revenue"], product.Goals);
        Assert.Equal(0, product.UpdatedAt.Ticks % 10);
        Assert.True(now - product.UpdatedAt < TimeSpan.FromTicks(10));
    }

    [Fact]
    public void Same_request_with_different_spelling_has_the_same_hash()
    {
        var a = ProductService.Hash(ProductRules.Validate(Valid(name: "AgriSense", category: "agritech")));
        var b = ProductService.Hash(ProductRules.Validate(Valid(name: " AgriSense  ", category: "AGRITECH")));
        var c = ProductService.Hash(ProductRules.Validate(Valid(name: "AgriSense 2")));
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(64, a.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has space")]
    [InlineData("ünïcode")]
    public void Invalid_idempotency_keys_are_rejected(string key)
    {
        Assert.Throws<ValidationException>(() => ProductService.NormalizeKey(key));
    }

    [Fact]
    public void Idempotency_key_is_trimmed_and_optional()
    {
        Assert.Null(ProductService.NormalizeKey(null));
        Assert.Equal("abc-123", ProductService.NormalizeKey(" abc-123 "));
        Assert.Throws<ValidationException>(() => ProductService.NormalizeKey(new string('k', ProductService.MaxIdempotencyKey + 1)));
    }
}

public class LookupsTests
{
    [Fact]
    public void Perspectives_are_the_five_tier_one_perspectives()
    {
        Assert.Equal(["design", "technical", "price", "sustainability", "investor"], Lookups.Perspectives.Select(p => p.Code));
        Assert.All(Lookups.Perspectives, p => Assert.False(string.IsNullOrWhiteSpace(p.Description)));
    }

    [Fact]
    public void Codes_are_unique_lower_case_slugs_within_each_list()
    {
        foreach (var (name, list) in Lookups.ByName)
        {
            Assert.NotEmpty(list);
            Assert.Equal(list.Count, list.Select(i => i.Code).Distinct().Count());
            Assert.All(list, i => Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", i.Code));
            Assert.All(list, i => Assert.True(i.Code.Length <= 40, $"{name}: {i.Code}"));
            Assert.All(list, i => Assert.False(string.IsNullOrWhiteSpace(i.Label)));
        }
    }

    [Fact]
    public void Match_is_case_insensitive_and_returns_the_canonical_code()
    {
        Assert.Equal("fintech", Lookups.Match(Lookups.Categories, " FinTech "));
        Assert.Null(Lookups.Match(Lookups.Categories, "FinTech Bank"));
        Assert.Null(Lookups.Match(Lookups.Categories, null));
    }
}
