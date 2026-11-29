using Founderos.Common.Observability;
using Microsoft.Extensions.Configuration;

namespace Founderos.Common.Configuration;

/// <summary>
/// Reads experiment toggles (CACHE_MODE, READINESS_MODE, ...). Every value read here is validated and
/// exported on <c>/metrics</c> as <c>founderos_mode{toggle="CACHE_MODE",mode="ttl"} 1</c>, so each benchmark
/// run records which configuration was active.
/// </summary>
public static class ExperimentModes
{
    /// <summary>Allowed values of <c>CACHE_MODE</c>.</summary>
    public static readonly IReadOnlyList<string> CacheModes = ["off", "ttl", "event"];
    /// <summary>Allowed values of <c>READINESS_MODE</c>.</summary>
    public static readonly IReadOnlyList<string> ReadinessModes = ["composition", "readmodel"];
    /// <summary>Allowed values of <c>RESILIENCE_MODE</c>.</summary>
    public static readonly IReadOnlyList<string> ResilienceModes = ["none", "retry", "breaker", "full"];
    /// <summary>Allowed values of <c>AI_PIPELINE_MODE</c>.</summary>
    public static readonly IReadOnlyList<string> AiPipelineModes = ["sync", "async", "async-cache", "full"];

    /// <summary>
    /// Returns the lower-case value of <paramref name="name"/>, or <paramref name="defaultValue"/> when unset,
    /// and records it in the mode gauge. Throws <see cref="InvalidOperationException"/> for a value that is not allowed.
    /// </summary>
    public static string GetMode(this IConfiguration configuration, string name, IReadOnlyList<string> allowed, string defaultValue)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(allowed);
        if (!allowed.Contains(defaultValue))
        {
            throw new ArgumentException($"Default '{defaultValue}' is not one of the allowed values.", nameof(defaultValue));
        }

        var raw = configuration[name];
        var value = string.IsNullOrWhiteSpace(raw) ? defaultValue : raw.Trim().ToLowerInvariant();
        if (!allowed.Contains(value))
        {
            throw new InvalidOperationException(
                $"{name}='{raw}' is not valid. Allowed: {string.Join(", ", allowed)}.");
        }

        FounderosMetrics.SetMode(name, value);
        return value;
    }
}
