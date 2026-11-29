namespace AiAdvisor.Data;

/// <summary>
/// One analysis request and, once done, its result. Private data: always filtered by tenant. The worker claims a
/// queued job by moving it to <c>running</c> with a conditional update, so two workers never run the same job.
/// </summary>
public sealed class AnalysisJob
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Optional link to the product in product-feedback (not checked: no cross-service reads).</summary>
    public Guid? ProductId { get; set; }

    /// <summary>One of <see cref="Domain.JobStatus"/>.</summary>
    public required string Status { get; set; }

    /// <summary>The normalised <see cref="Domain.AnalysisInput"/> as JSON.</summary>
    public required string InputJson { get; set; }

    /// <summary>SHA-256 of the normalised input (cache key part).</summary>
    public required string InputHash { get; set; }

    public string? Provider { get; set; }

    public bool Cached { get; set; }

    /// <summary>The <see cref="Domain.AnalysisResult"/> as JSON, once completed.</summary>
    public string? ResultJson { get; set; }

    public string? Error { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>
/// Remembers an <c>Idempotency-Key</c> of <c>POST /api/ai/analyses</c>, so a retried request returns the first job
/// instead of creating a second one. Same shape as product-feedback's <c>idempotency_keys</c>.
/// </summary>
public sealed class IdempotencyRecord
{
    public Guid TenantId { get; set; }

    public string Scope { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    /// <summary>SHA-256 (hex) of the normalised request; a different body with the same key is rejected.</summary>
    public string RequestHash { get; set; } = string.Empty;

    public Guid ResourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
