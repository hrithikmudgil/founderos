using System.Text.Json;
using AiAdvisor.Caching;
using AiAdvisor.Data;
using AiAdvisor.Domain;
using AiAdvisor.Providers;

namespace AiAdvisor.Jobs;

/// <summary>
/// Produces the result of one job. <see cref="AnalysisService"/> looks in the result cache once, when the job is created
/// (modes <c>async-cache</c> and <c>full</c>); on a miss <see cref="RunAsync"/> calls the provider chain and stores the
/// answer in the cache. The worker does not look again, so every job counts exactly one hit or miss.
/// Changes the tracked <see cref="AnalysisJob"/>; the caller saves it.
/// </summary>
public sealed class AnalysisRunner(
    ProviderChain chain, IResultCache cache, AiOptions options, TimeProvider time, ILogger<AnalysisRunner> logger)
{
    public string CacheKey(AnalysisJob job) => CacheKeys.Analysis(chain.Names, job.InputHash);

    /// <summary>Completes <paramref name="job"/> from the cache if the input was analysed before. Returns false on a miss.</summary>
    public async Task<bool> TryCompleteFromCacheAsync(AnalysisJob job, CancellationToken ct)
    {
        var hit = await cache.GetAsync(CacheKey(job), ct);
        if (hit is null) return false;
        Complete(job, hit.Provider, hit.Result, cached: true);
        return true;
    }

    /// <summary>Runs the job to <c>completed</c> or <c>failed</c>. Never throws for a provider failure.</summary>
    public async Task RunAsync(AnalysisJob job, CancellationToken ct)
    {
        var input = JsonSerializer.Deserialize<AnalysisInput>(job.InputJson, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException($"Job {job.Id} has no input.");
        try
        {
            var (provider, result) = await chain.AnalyzeAsync(input, ct);
            Complete(job, provider, result, cached: false);
            await cache.SetAsync(CacheKey(job), new CachedAnalysis(provider, result), ct);
        }
        catch (AllProvidersFailedException ex)
        {
            logger.LogWarning("Analysis job {JobId} failed: {Error}", job.Id, ex.Message);
            job.Status = JobStatus.Failed;
            job.Error = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
            job.CompletedAt = time.GetUtcNow();
            AiMetrics.Jobs.WithLabels("failed").Inc();
        }
    }

    private void Complete(AnalysisJob job, string provider, AnalysisResult result, bool cached)
    {
        job.Status = JobStatus.Completed;
        job.Provider = provider;
        job.Cached = cached;
        job.ResultJson = JsonSerializer.Serialize(result, JsonSerializerOptions.Web);
        job.Error = null;
        job.CompletedAt = time.GetUtcNow();
        AiMetrics.Jobs.WithLabels("completed").Inc();
        AiMetrics.JobDuration.WithLabels(options.PipelineMode).Observe(Math.Max(0, (job.CompletedAt.Value - job.CreatedAt).TotalSeconds));
    }
}
