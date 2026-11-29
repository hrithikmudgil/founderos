using System.Threading.Channels;
using AiAdvisor.Data;
using AiAdvisor.Domain;
using Microsoft.EntityFrameworkCore;

namespace AiAdvisor.Jobs;

/// <summary>Wakes the worker as soon as a job is queued, instead of waiting for the next poll.</summary>
public sealed class JobSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify() => _channel.Writer.TryWrite(true);

    /// <summary>Returns when notified or after <paramref name="timeout"/>, whichever comes first.</summary>
    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            await _channel.Reader.ReadAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Poll interval elapsed.
        }
    }
}

/// <summary>
/// Runs queued jobs. Jobs live in PostgreSQL, so none is lost when the service restarts: each pass picks up queued
/// jobs oldest first, claims each with a conditional update (<c>queued</c> to <c>running</c>), runs it and saves the
/// result. A job left <c>running</c> longer than <see cref="Lease"/> (the process died) is queued again, at most
/// <see cref="MaxAttempts"/> times in total.
/// </summary>
public sealed class AnalysisWorker(IServiceScopeFactory scopes, JobSignal signal, TimeProvider time, ILogger<AnalysisWorker> logger)
    : BackgroundService
{
    public const int BatchSize = 16;
    public const int Concurrency = 4;
    public const int MaxAttempts = 3;
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await ProcessPendingAsync(stoppingToken) == BatchSize) continue;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Analysis worker pass failed; retrying after {Interval}", PollInterval);
            }
            await signal.WaitAsync(PollInterval, stoppingToken);
        }
    }

    /// <summary>One pass: recover expired jobs, then run up to <see cref="BatchSize"/> queued jobs. Returns how many ran.</summary>
    public async Task<int> ProcessPendingAsync(CancellationToken ct)
    {
        List<Guid> ids;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AiDb>();
            await RecoverExpiredAsync(db, ct);
            ids = await db.AnalysisJobs.AsNoTracking()
                .Where(j => j.Status == JobStatus.Queued)
                .OrderBy(j => j.CreatedAt).ThenBy(j => j.Id)
                .Select(j => j.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
        }

        var ran = 0;
        await Parallel.ForEachAsync(ids, new ParallelOptions { MaxDegreeOfParallelism = Concurrency, CancellationToken = ct },
            async (id, token) =>
            {
                if (await RunOneAsync(id, token)) Interlocked.Increment(ref ran);
            });
        return ran;
    }

    private async Task<bool> RunOneAsync(Guid id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AiDb>();
        var now = time.GetUtcNow();
        var claimed = await db.AnalysisJobs
            .Where(j => j.Id == id && j.Status == JobStatus.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, JobStatus.Running)
                .SetProperty(j => j.StartedAt, now)
                .SetProperty(j => j.Attempts, j => j.Attempts + 1), ct);
        if (claimed == 0) return false; // another worker took it

        var job = await db.AnalysisJobs.SingleAsync(j => j.Id == id, ct);
        using (logger.BeginScope(new Dictionary<string, object> { ["JobId"] = id }))
        {
            await scope.ServiceProvider.GetRequiredService<AnalysisRunner>().RunAsync(job, ct);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Analysis job {JobId} {Status} (provider {Provider}, cached {Cached})", id, job.Status, job.Provider, job.Cached);
        }
        return true;
    }

    private async Task RecoverExpiredAsync(AiDb db, CancellationToken ct)
    {
        var cutoff = time.GetUtcNow() - Lease;
        var now = time.GetUtcNow();
        var failed = await db.AnalysisJobs
            .Where(j => j.Status == JobStatus.Running && j.StartedAt < cutoff && j.Attempts >= MaxAttempts)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.Status, JobStatus.Failed)
                .SetProperty(j => j.Error, "The job did not finish after several attempts.")
                .SetProperty(j => j.CompletedAt, now), ct);
        var requeued = await db.AnalysisJobs
            .Where(j => j.Status == JobStatus.Running && j.StartedAt < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, JobStatus.Queued), ct);
        if (failed + requeued > 0)
        {
            logger.LogWarning("Recovered expired analysis jobs: {Requeued} queued again, {Failed} failed", requeued, failed);
        }
        if (failed > 0) AiMetrics.Jobs.WithLabels("failed").Inc(failed);
    }
}
