using AiAdvisor.Domain;

namespace AiAdvisor.Providers;

/// <summary>
/// One source of AI analysis (ADR-0004). Implementations: <see cref="RulesProvider"/> (templates, always available)
/// and <see cref="MockProvider"/> (configurable latency and error rate, for tests and benchmarks). B-05 adds
/// <c>GeminiProvider</c>. A provider throws when it cannot answer; <see cref="ProviderChain"/> then tries the next one.
/// </summary>
public interface IAnalysisProvider
{
    /// <summary>Name used in <c>AI_PROVIDER_CHAIN</c>, in job results and in metrics, for example <c>rules</c>.</summary>
    string Name { get; }

    Task<AnalysisResult> AnalyzeAsync(AnalysisInput input, CancellationToken ct);
}

/// <summary>Provider names accepted in <c>AI_PROVIDER_CHAIN</c>.</summary>
public static class ProviderNames
{
    public const string Gemini = "gemini";
    public const string Rules = "rules";
    public const string Mock = "mock";
}
