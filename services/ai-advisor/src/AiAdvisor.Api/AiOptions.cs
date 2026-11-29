using System.Globalization;
using AiAdvisor.Providers;
using Founderos.Common.Configuration;
using Founderos.Common.Observability;

namespace AiAdvisor;

/// <summary>Environment variables read only by ai-advisor (names from CLAUDE.md).</summary>
public static class AiEnvNames
{
    public const string ProviderChain = "AI_PROVIDER_CHAIN";
    public const string PipelineMode = "AI_PIPELINE_MODE";
    public const string MockLatencyMs = "AI_MOCK_LATENCY_MS";
    public const string MockErrorRate = "AI_MOCK_ERROR_RATE";
}

/// <summary>Values of <c>AI_PIPELINE_MODE</c> (experiment E4).</summary>
public static class PipelineModes
{
    /// <summary>The request calls the provider chain itself and answers 200 with the result. No cache.</summary>
    public const string Sync = "sync";
    /// <summary>202 and a job; the background worker calls the provider chain. No cache.</summary>
    public const string Async = "async";
    /// <summary>As <see cref="Async"/>, plus the Redis result cache.</summary>
    public const string AsyncCache = "async-cache";
    /// <summary>As <see cref="AsyncCache"/>; B-05 adds the limiter and circuit breaker here.</summary>
    public const string Full = "full";
}

/// <summary>AI pipeline settings, read once at start-up. Invalid values stop the service with one message naming each.</summary>
public sealed class AiOptions
{
    public const int MaxMockLatencyMs = 120_000;

    /// <summary>Default of <c>AI_PIPELINE_MODE</c>, as in <c>.env.example</c>.</summary>
    public const string DefaultPipelineMode = PipelineModes.Full;

    /// <summary>Default of <c>AI_PROVIDER_CHAIN</c> when unset: rules only, so no key is ever needed.</summary>
    public const string DefaultChain = ProviderNames.Rules;

    public required string PipelineMode { get; init; }

    /// <summary>Provider names in the order they are tried, as configured (may include <c>gemini</c>).</summary>
    public required IReadOnlyList<string> ProviderChain { get; init; }

    public int MockLatencyMs { get; init; }

    /// <summary>Share of mock calls that fail, 0 to 1.</summary>
    public double MockErrorRate { get; init; }

    public bool UsesCache => PipelineMode is PipelineModes.AsyncCache or PipelineModes.Full;

    public bool IsSync => PipelineMode == PipelineModes.Sync;

    /// <summary>
    /// Reads and validates the settings and records the active pipeline mode and provider chain in the
    /// <c>founderos_mode</c> gauge on <c>/metrics</c>.
    /// </summary>
    public static AiOptions Load(IConfiguration configuration)
    {
        var problems = new List<string>();

        var mode = configuration.GetMode(AiEnvNames.PipelineMode, ExperimentModes.AiPipelineModes, DefaultPipelineMode);

        var rawChain = configuration[AiEnvNames.ProviderChain];
        var chain = (string.IsNullOrWhiteSpace(rawChain) ? DefaultChain : rawChain)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.ToLowerInvariant())
            .ToList();
        string[] known = [ProviderNames.Gemini, ProviderNames.Rules, ProviderNames.Mock];
        var unknown = chain.Where(n => !known.Contains(n)).ToList();
        if (chain.Count == 0) problems.Add($"{AiEnvNames.ProviderChain} names no provider");
        if (unknown.Count > 0)
        {
            problems.Add($"{AiEnvNames.ProviderChain} has unknown provider(s) {string.Join(", ", unknown)} (allowed: {string.Join(", ", known)})");
        }
        if (chain.Distinct().Count() != chain.Count) problems.Add($"{AiEnvNames.ProviderChain} names a provider twice");

        var latency = 0;
        var rawLatency = configuration[AiEnvNames.MockLatencyMs];
        if (!string.IsNullOrWhiteSpace(rawLatency) &&
            (!int.TryParse(rawLatency, NumberStyles.None, CultureInfo.InvariantCulture, out latency) || latency > MaxMockLatencyMs))
        {
            problems.Add($"{AiEnvNames.MockLatencyMs} must be a whole number from 0 to {MaxMockLatencyMs}");
        }

        var errorRate = 0d;
        var rawRate = configuration[AiEnvNames.MockErrorRate];
        if (!string.IsNullOrWhiteSpace(rawRate) &&
            (!double.TryParse(rawRate, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out errorRate) || errorRate is < 0 or > 1))
        {
            problems.Add($"{AiEnvNames.MockErrorRate} must be a number from 0 to 1");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"Invalid configuration for ai-advisor: {string.Join("; ", problems)}.");
        }

        FounderosMetrics.SetMode(AiEnvNames.ProviderChain, string.Join(',', chain));
        return new AiOptions { PipelineMode = mode, ProviderChain = chain, MockLatencyMs = latency, MockErrorRate = errorRate };
    }
}
