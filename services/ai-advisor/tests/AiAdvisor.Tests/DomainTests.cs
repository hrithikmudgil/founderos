using AiAdvisor.Caching;
using AiAdvisor.Domain;
using AiAdvisor.Providers;
using Founderos.Common.Errors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AiAdvisor.Tests;

internal static class Samples
{
    public static AnalysisRequest Request(
        string name = "KrishiLink", string? description = "A marketplace that connects 1200 farmers with local buyers.",
        string category = "agritech", string market = "rural", string[]? goals = null, string[]? perspectives = null,
        string? tagline = null, Guid? productId = null) =>
        new(productId, name, tagline, description, category, market, goals ?? ["raise-funding"], perspectives);

    public static AnalysisInput Input(string[]? perspectives = null, string description = "A marketplace that connects 1200 farmers with local buyers.") =>
        AnalysisRules.Normalize(Request(description: description, perspectives: perspectives));
}

public sealed class AnalysisRulesTests
{
    [Fact]
    public void Normalize_trims_lowercases_sorts_and_defaults_perspectives()
    {
        var input = AnalysisRules.Normalize(new AnalysisRequest(
            null, "  Krishi   Link ", "  ", "  A marketplace\n that connects   farmers with buyers. ", " AgriTech ", "RURAL",
            ["raise-funding", "Validate-Idea", "raise-funding"], null));

        Assert.Equal("Krishi Link", input.Name);
        Assert.Null(input.Tagline);
        Assert.Equal("A marketplace that connects farmers with buyers.", input.Description);
        Assert.Equal("agritech", input.Category);
        Assert.Equal("rural", input.TargetMarket);
        Assert.Equal(["raise-funding", "validate-idea"], input.Goals);
        Assert.Equal(Perspectives.All, input.Perspectives);
    }

    [Fact]
    public void Perspectives_are_deduplicated_in_display_order()
    {
        var input = AnalysisRules.Normalize(Samples.Request(perspectives: ["investor", "Design", "investor"]));
        Assert.Equal(["design", "investor"], input.Perspectives);
    }

    [Fact]
    public void Equivalent_requests_have_the_same_hash_and_different_ones_do_not()
    {
        var a = AnalysisRules.Normalize(Samples.Request(goals: ["raise-funding", "first-customers"], perspectives: ["price", "design"]));
        var b = AnalysisRules.Normalize(Samples.Request(goals: ["first-customers", "RAISE-FUNDING"], perspectives: ["design", "price"]) with
        {
            Name = "  KrishiLink  ",
        });
        var c = AnalysisRules.Normalize(Samples.Request(name: "Other"));

        Assert.Equal(AnalysisRules.Hash(a), AnalysisRules.Hash(b));
        Assert.NotEqual(AnalysisRules.Hash(a), AnalysisRules.Hash(c));
        Assert.Matches("^[0-9a-f]{64}$", AnalysisRules.Hash(a));
    }

    [Fact]
    public void Invalid_requests_name_every_field()
    {
        var ex = Assert.Throws<ValidationException>(() => AnalysisRules.Normalize(new AnalysisRequest(
            null, "", null, "too short", "Not A Code!", null, ["ok", "bad code"], ["design", "customer"])));

        Assert.Equal(
            ["category", "description", "goals", "name", "perspectives", "targetMarket"],
            ex.Errors.Keys.Order());
    }

    [Fact]
    public void Null_body_is_a_validation_error()
    {
        Assert.Throws<ValidationException>(() => AnalysisRules.Normalize(null));
    }

    [Fact]
    public void Unknown_category_and_goal_codes_are_accepted()
    {
        var input = AnalysisRules.Normalize(Samples.Request(category: "spacetech", goals: ["new-goal"]));
        Assert.Equal("spacetech", input.Category);
    }
}

public sealed class RulesProviderTests
{
    [Fact]
    public async Task Returns_one_entry_per_requested_perspective_with_advice()
    {
        var input = Samples.Input(["design", "price", "investor"]);
        var result = await new RulesProvider().AnalyzeAsync(input, CancellationToken.None);

        Assert.Equal(["design", "price", "investor"], result.Perspectives.Select(p => p.Perspective));
        Assert.All(result.Perspectives, p =>
        {
            Assert.NotEmpty(p.SuggestedChanges);
            Assert.NotEmpty(p.Techniques);
        });
        Assert.Contains("KrishiLink", result.Summary);
        Assert.Contains("Rural markets", result.MarketSummary);
    }

    [Fact]
    public void Is_deterministic()
    {
        var input = Samples.Input();
        Assert.Equal(
            System.Text.Json.JsonSerializer.Serialize(RulesProvider.Analyze(input)),
            System.Text.Json.JsonSerializer.Serialize(RulesProvider.Analyze(input)));
    }

    [Fact]
    public void Advice_follows_signals_in_the_input()
    {
        var noNumbers = RulesProvider.Analyze(Samples.Input(description: "A marketplace that connects farmers with local buyers."));
        var withNumbers = RulesProvider.Analyze(Samples.Input());

        static IReadOnlyList<string> Investor(AnalysisResult r) => r.Perspectives.Single(p => p.Perspective == "investor").SuggestedChanges;
        Assert.Contains(Investor(noNumbers), s => s.Contains("traction numbers"));
        Assert.DoesNotContain(Investor(withNumbers), s => s.Contains("traction numbers"));
        // Goal raise-funding adds deck advice; no tagline adds tagline advice; rural adds local-language advice.
        Assert.Contains(Investor(withNumbers), s => s.Contains("deck"));
        var design = withNumbers.Perspectives.Single(p => p.Perspective == "design").SuggestedChanges;
        Assert.Contains(design, s => s.Contains("tagline"));
        Assert.Contains(design, s => s.Contains("local languages"));
    }
}

public sealed class MockProviderTests
{
    private static AiOptions Options(double errorRate = 0, int latency = 0) => new()
    {
        PipelineMode = "full", ProviderChain = ["mock"], MockErrorRate = errorRate, MockLatencyMs = latency,
    };

    [Fact]
    public async Task Answers_without_errors_by_default()
    {
        var result = await new MockProvider(Options(), new Random(1)).AnalyzeAsync(Samples.Input(["technical"]), CancellationToken.None);
        Assert.Equal("technical", Assert.Single(result.Perspectives).Perspective);
    }

    [Fact]
    public async Task Error_rate_one_always_fails()
    {
        var provider = new MockProvider(Options(errorRate: 1), new Random(1));
        await Assert.ThrowsAsync<ProviderException>(() => provider.AnalyzeAsync(Samples.Input(), CancellationToken.None));
    }

    [Fact]
    public async Task Error_rate_is_roughly_honoured()
    {
        var provider = new MockProvider(Options(errorRate: 0.3), new Random(42));
        var failures = 0;
        for (var i = 0; i < 1000; i++)
        {
            try { await provider.AnalyzeAsync(Samples.Input(), CancellationToken.None); }
            catch (ProviderException) { failures++; }
        }
        Assert.InRange(failures, 240, 360);
    }

    [Fact]
    public async Task Latency_is_applied()
    {
        var provider = new MockProvider(Options(latency: 100), new Random(1));
        var started = TimeProvider.System.GetTimestamp();
        await provider.AnalyzeAsync(Samples.Input(), CancellationToken.None);
        Assert.True(TimeProvider.System.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(90));
    }
}

public sealed class ProviderChainTests
{
    private sealed class Failing(string name) : IAnalysisProvider
    {
        public int Calls;
        public string Name => name;
        public Task<AnalysisResult> AnalyzeAsync(AnalysisInput input, CancellationToken ct)
        {
            Calls++;
            throw new ProviderException(name, "down");
        }
    }

    private static ProviderChain Chain(string chain, params IAnalysisProvider[] providers) => new(
        new AiOptions { PipelineMode = "full", ProviderChain = chain.Split(',') }, providers, NullLogger<ProviderChain>.Instance);

    [Fact]
    public async Task Falls_back_to_the_next_provider()
    {
        var failing = new Failing("mock");
        var (provider, result) = await Chain("mock,rules", failing, new RulesProvider()).AnalyzeAsync(Samples.Input(), CancellationToken.None);
        Assert.Equal("rules", provider);
        Assert.Equal(1, failing.Calls);
        Assert.NotEmpty(result.Perspectives);
    }

    [Fact]
    public async Task Fails_when_every_provider_fails()
    {
        var ex = await Assert.ThrowsAsync<AllProvidersFailedException>(() =>
            Chain("mock", new Failing("mock"), new RulesProvider()).AnalyzeAsync(Samples.Input(), CancellationToken.None));
        Assert.Contains("mock: down", ex.Message);
    }

    [Fact]
    public void Gemini_is_skipped_until_B05()
    {
        Assert.Equal(["rules"], Chain("gemini,rules", new RulesProvider()).Names);
        Assert.Throws<InvalidOperationException>(() => Chain("gemini", new RulesProvider()));
    }
}

public sealed class AiOptionsTests
{
    private static AiOptions Load(params (string Key, string Value)[] values) => AiOptions.Load(
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => KeyValuePair.Create(v.Key, (string?)v.Value))).Build());

    [Fact]
    public void Defaults_are_full_mode_and_rules_only()
    {
        var o = Load();
        Assert.Equal("full", o.PipelineMode);
        Assert.Equal(["rules"], o.ProviderChain);
        Assert.True(o.UsesCache);
        Assert.False(o.IsSync);
    }

    [Theory]
    [InlineData("sync", false, true)]
    [InlineData("async", false, false)]
    [InlineData("async-cache", true, false)]
    [InlineData("FULL", true, false)]
    public void Modes_switch_cache_and_sync(string mode, bool cache, bool sync)
    {
        var o = Load((AiEnvNames.PipelineMode, mode));
        Assert.Equal(cache, o.UsesCache);
        Assert.Equal(sync, o.IsSync);
    }

    [Fact]
    public void Reads_chain_and_mock_settings()
    {
        var o = Load((AiEnvNames.ProviderChain, " Mock , rules "), (AiEnvNames.MockLatencyMs, "250"), (AiEnvNames.MockErrorRate, "0.25"));
        Assert.Equal(["mock", "rules"], o.ProviderChain);
        Assert.Equal(250, o.MockLatencyMs);
        Assert.Equal(0.25, o.MockErrorRate);
    }

    [Fact]
    public void Invalid_values_are_all_reported()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Load(
            (AiEnvNames.ProviderChain, "openai,rules"), (AiEnvNames.MockLatencyMs, "-5"), (AiEnvNames.MockErrorRate, "2")));
        Assert.Contains("openai", ex.Message);
        Assert.Contains(AiEnvNames.MockLatencyMs, ex.Message);
        Assert.Contains(AiEnvNames.MockErrorRate, ex.Message);
    }

    [Fact]
    public void Invalid_pipeline_mode_stops_start_up()
    {
        Assert.Throws<InvalidOperationException>(() => Load((AiEnvNames.PipelineMode, "fast")));
    }
}

public sealed class RedisUrlTests
{
    [Fact]
    public void Parses_redis_uri_with_password_and_database()
    {
        var o = RedisUrl.Parse("redis://:secret@cache:6380/2");
        Assert.Equal("cache:6380", o.EndPoints.Single().ToString()!.Replace("Unspecified/", ""));
        Assert.Equal("secret", o.Password);
        Assert.Equal(2, o.DefaultDatabase);
        Assert.False(o.AbortOnConnectFail);
    }

    [Fact]
    public void Defaults_port_and_accepts_plain_configuration()
    {
        Assert.EndsWith(":6379", RedisUrl.Parse("redis://localhost").EndPoints.Single().ToString());
        Assert.EndsWith(":6379", RedisUrl.Parse("localhost:6379").EndPoints.Single().ToString());
    }

    [Fact]
    public void Cache_key_contains_chain_and_hash()
    {
        Assert.Equal("ai:analysis:v1:mock,rules:abc", CacheKeys.Analysis(["mock", "rules"], "abc"));
    }
}
