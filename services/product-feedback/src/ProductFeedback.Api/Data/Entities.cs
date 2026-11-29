namespace ProductFeedback.Data;

/// <summary>
/// A product submitted by a founder (journey step 4). Private to the owner's tenant: every query filters by
/// <see cref="TenantId"/> from the token.
/// </summary>
public sealed class Product
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }

    /// <summary>The founder who created it (<c>sub</c> of the token).</summary>
    public Guid OwnerId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Tagline { get; set; }
    public string? Description { get; set; }

    /// <summary>Code from <see cref="Domain.Lookups.Categories"/>.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Code from <see cref="Domain.Lookups.TargetMarkets"/>.</summary>
    public string TargetMarket { get; set; } = string.Empty;

    /// <summary>Codes from <see cref="Domain.Lookups.BusinessGoals"/>, in the order given.</summary>
    public List<string> Goals { get; set; } = [];

    public string? WebsiteUrl { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Remembers an <c>Idempotency-Key</c> of a create request, so a retried POST returns the resource created by
/// the first attempt instead of creating a second one. Scoped per tenant and operation.
/// </summary>
public sealed class IdempotencyRecord
{
    public Guid TenantId { get; set; }

    /// <summary>The operation, for example <c>POST /api/products</c>.</summary>
    public string Scope { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    /// <summary>SHA-256 (hex) of the normalised request; a different body with the same key is rejected.</summary>
    public string RequestHash { get; set; } = string.Empty;

    /// <summary>Id of the resource the first request created.</summary>
    public Guid ResourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
