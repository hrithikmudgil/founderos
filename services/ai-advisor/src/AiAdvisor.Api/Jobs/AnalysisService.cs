using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AiAdvisor.Data;
using AiAdvisor.Domain;
using Founderos.Common.Auth;
using Founderos.Common.Errors;
using Microsoft.EntityFrameworkCore;

namespace AiAdvisor.Jobs;

/// <summary>
/// Creates and reads analysis jobs. Every query is filtered by the caller's tenant id; another tenant's job is a 404.
/// </summary>
public sealed class AnalysisService(AiDb db, AnalysisRunner runner, JobSignal signal, AiOptions options, TimeProvider time)
{
    public const string CreateScope = "POST /api/ai/analyses";
    public const int MaxIdempotencyKey = 200;

    /// <summary>Result of a create: the job, and whether it came from an earlier request with the same key.</summary>
    public sealed record CreateResult(AnalysisJobResponse Job, bool Replayed);

    /// <summary>
    /// Validates the request and creates a job. In <c>sync</c> mode the provider chain runs inside this call; otherwise
    /// the job is queued for <see cref="AnalysisWorker"/>, unless the result cache already has the answer (the job is
    /// then completed at once with <c>cached: true</c>). With an <paramref name="idempotencyKey"/>, a repeat of the same
    /// request returns the first job; the same key with a different body is 422.
    /// </summary>
    public async Task<CreateResult> CreateAsync(
        Guid userId, Guid tenantId, string? role, AnalysisRequest? request, string? idempotencyKey, CancellationToken ct)
    {
        if (role != Roles.Founder) throw new ForbiddenException("Only founders can request an AI analysis.");
        var input = AnalysisRules.Normalize(request);
        var key = NormalizeKey(idempotencyKey);
        var requestHash = key is null ? null : RequestHash(request!.ProductId, input);

        if (key is not null)
        {
            var replay = await ReplayAsync(tenantId, key, requestHash!, ct);
            if (replay is not null) return new CreateResult(replay, Replayed: true);
        }

        var job = new AnalysisJob
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            ProductId = request!.ProductId,
            Status = JobStatus.Queued,
            InputJson = JsonSerializer.Serialize(input, JsonSerializerOptions.Web),
            InputHash = AnalysisRules.Hash(input),
            CreatedAt = time.GetUtcNow(),
        };

        // The cache is a no-op in sync and async modes (NoResultCache).
        if (!await runner.TryCompleteFromCacheAsync(job, ct) && options.IsSync)
        {
            job.Status = JobStatus.Running;
            job.StartedAt = job.CreatedAt;
            job.Attempts = 1;
            await runner.RunAsync(job, ct);
        }

        db.AnalysisJobs.Add(job);
        if (key is not null)
        {
            db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                TenantId = tenantId, Scope = CreateScope, Key = key, RequestHash = requestHash!, ResourceId = job.Id, CreatedAt = job.CreatedAt,
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (key is not null)
        {
            // A parallel request with the same key won the race on the primary key of idempotency_keys.
            db.ChangeTracker.Clear();
            var replay = await ReplayAsync(tenantId, key, requestHash!, ct);
            if (replay is not null) return new CreateResult(replay, Replayed: true);
            throw;
        }

        if (job.Status == JobStatus.Queued) signal.Notify();
        return new CreateResult(ToResponse(job), Replayed: false);
    }

    public async Task<AnalysisJobResponse> GetAsync(Guid tenantId, Guid id, CancellationToken ct)
    {
        var job = await db.AnalysisJobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id && j.TenantId == tenantId, ct)
            ?? throw new NotFoundException("The analysis does not exist.");
        return ToResponse(job);
    }

    internal static AnalysisJobResponse ToResponse(AnalysisJob job) => new(
        job.Id, job.Status, job.ProductId, job.Provider, job.Cached, job.CreatedAt, job.CompletedAt,
        job.ResultJson is null ? null : JsonSerializer.Deserialize<AnalysisResult>(job.ResultJson, JsonSerializerOptions.Web),
        job.Error);

    private async Task<AnalysisJobResponse?> ReplayAsync(Guid tenantId, string key, string hash, CancellationToken ct)
    {
        var record = await db.IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(r => r.TenantId == tenantId && r.Scope == CreateScope && r.Key == key, ct);
        if (record is null) return null;
        if (record.RequestHash != hash)
        {
            throw new AppException(StatusCodes.Status422UnprocessableEntity, "Idempotency key reused",
                "This Idempotency-Key was already used with a different request body.");
        }
        return await GetAsync(tenantId, record.ResourceId, ct);
    }

    /// <summary>Null if absent; otherwise 1 to 200 visible ASCII characters (400 if not).</summary>
    internal static string? NormalizeKey(string? key)
    {
        if (key is null) return null;
        var k = key.Trim();
        if (k.Length is 0 or > MaxIdempotencyKey || k.Any(c => c is < '!' or > '~'))
        {
            throw new ValidationException("Idempotency-Key",
                $"Must be 1 to {MaxIdempotencyKey} visible ASCII characters (a UUID is a good choice).");
        }
        return k;
    }

    private static string RequestHash(Guid? productId, AnalysisInput input) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(productId + "|" + AnalysisRules.Hash(input))));
}
