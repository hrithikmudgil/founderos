using Prometheus;

namespace AiAdvisor;

/// <summary>Service metrics on <c>/metrics</c>, next to the shared HTTP metrics and <c>founderos_mode</c>.</summary>
internal static class AiMetrics
{
    public static readonly Counter Jobs = Metrics.CreateCounter(
        "founderos_ai_jobs_total",
        "Finished analysis jobs by result (completed, failed).",
        new CounterConfiguration { LabelNames = ["result"] });

    public static readonly Counter ProviderCalls = Metrics.CreateCounter(
        "founderos_ai_provider_calls_total",
        "Provider calls by provider (rules, mock, gemini) and result (success, failure).",
        new CounterConfiguration { LabelNames = ["provider", "result"] });

    public static readonly Histogram ProviderDuration = Metrics.CreateHistogram(
        "founderos_ai_provider_duration_seconds",
        "Duration of successful provider calls.",
        new HistogramConfiguration
        {
            LabelNames = ["provider"],
            Buckets = [0.005, 0.01, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 30],
        });

    public static readonly Counter Cache = Metrics.CreateCounter(
        "founderos_ai_cache_total",
        "Result cache lookups and writes by result (hit, miss, error).",
        new CounterConfiguration { LabelNames = ["result"] });

    public static readonly Histogram JobDuration = Metrics.CreateHistogram(
        "founderos_ai_job_duration_seconds",
        "Time from job creation to completion, by mode (sync, async, async-cache, full).",
        new HistogramConfiguration
        {
            LabelNames = ["mode"],
            Buckets = [0.005, 0.01, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 30, 60],
        });
}
