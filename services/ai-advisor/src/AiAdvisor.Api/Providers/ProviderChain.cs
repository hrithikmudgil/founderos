using AiAdvisor.Domain;

namespace AiAdvisor.Providers;

/// <summary>
/// Tries the providers of <c>AI_PROVIDER_CHAIN</c> in order and returns the first answer. A provider that throws is
/// counted and skipped. A-07 has a plain fallback only; B-05 adds the limiter, retry on HTTP 429 and the circuit
/// breaker. <c>gemini</c> is accepted in the chain but skipped until B-05 adds the provider.
/// </summary>
public sealed class ProviderChain
{
    private readonly IReadOnlyList<IAnalysisProvider> _providers;
    private readonly ILogger<ProviderChain> _logger;

    public ProviderChain(AiOptions options, IEnumerable<IAnalysisProvider> available, ILogger<ProviderChain> logger)
    {
        _logger = logger;
        var byName = available.ToDictionary(p => p.Name, StringComparer.Ordinal);
        var providers = new List<IAnalysisProvider>();
        foreach (var name in options.ProviderChain)
        {
            if (byName.TryGetValue(name, out var provider)) providers.Add(provider);
            else logger.LogWarning("Provider {Provider} in {Variable} is not available yet (B-05); skipped", name, AiEnvNames.ProviderChain);
        }
        if (providers.Count == 0)
        {
            throw new InvalidOperationException(
                $"Invalid configuration for ai-advisor: {AiEnvNames.ProviderChain}='{string.Join(',', options.ProviderChain)}' " +
                $"has no available provider. Use {ProviderNames.Rules} or {ProviderNames.Mock} (for example 'gemini,rules').");
        }
        _providers = providers;
    }

    /// <summary>Names of the providers actually tried, in order (also part of the result cache key).</summary>
    public IReadOnlyList<string> Names => [.. _providers.Select(p => p.Name)];

    /// <summary>Returns the first successful result and the provider that produced it.</summary>
    /// <exception cref="AllProvidersFailedException">Every provider failed.</exception>
    public async Task<(string Provider, AnalysisResult Result)> AnalyzeAsync(AnalysisInput input, CancellationToken ct)
    {
        var errors = new List<string>();
        foreach (var provider in _providers)
        {
            var started = TimeProvider.System.GetTimestamp();
            try
            {
                var result = await provider.AnalyzeAsync(input, ct);
                AiMetrics.ProviderCalls.WithLabels(provider.Name, "success").Inc();
                AiMetrics.ProviderDuration.WithLabels(provider.Name).Observe(TimeProvider.System.GetElapsedTime(started).TotalSeconds);
                return (provider.Name, result);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                AiMetrics.ProviderCalls.WithLabels(provider.Name, "failure").Inc();
                _logger.LogWarning(ex, "Provider {Provider} failed; trying the next one", provider.Name);
                errors.Add(ex is ProviderException ? ex.Message : $"{provider.Name}: {ex.GetType().Name}");
            }
        }
        throw new AllProvidersFailedException(errors);
    }
}

/// <summary>No provider in the chain produced an analysis.</summary>
public sealed class AllProvidersFailedException(IReadOnlyList<string> errors)
    : Exception("Every AI provider failed: " + string.Join("; ", errors));
