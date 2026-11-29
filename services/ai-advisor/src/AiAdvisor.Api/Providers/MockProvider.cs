using AiAdvisor.Domain;

namespace AiAdvisor.Providers;

/// <summary>
/// Stand-in for a hosted model in tests and benchmarks (experiment E4). Waits <c>AI_MOCK_LATENCY_MS</c>, then fails
/// with probability <c>AI_MOCK_ERROR_RATE</c> or returns a short fixed analysis. Never calls the network.
/// </summary>
public sealed class MockProvider(AiOptions options, Random random) : IAnalysisProvider
{
    public string Name => ProviderNames.Mock;

    public async Task<AnalysisResult> AnalyzeAsync(AnalysisInput input, CancellationToken ct)
    {
        if (options.MockLatencyMs > 0) await Task.Delay(options.MockLatencyMs, ct);
        if (options.MockErrorRate > 0 && random.NextDouble() < options.MockErrorRate)
        {
            throw new ProviderException(Name, "Injected mock failure (AI_MOCK_ERROR_RATE).");
        }

        return new AnalysisResult(
            $"Mock analysis of {input.Name}.",
            $"Mock market summary for {input.Category} in {input.TargetMarket}.",
            [.. input.Perspectives.Select(p => new PerspectiveAnalysis(
                p, [$"Mock suggested change for {p}."], [$"Mock technique for {p}."]))]);
    }
}

/// <summary>A provider could not produce an analysis (timeout, quota, bad answer, injected fault).</summary>
public sealed class ProviderException(string provider, string message, Exception? inner = null)
    : Exception($"{provider}: {message}", inner)
{
    public string Provider { get; } = provider;
}
