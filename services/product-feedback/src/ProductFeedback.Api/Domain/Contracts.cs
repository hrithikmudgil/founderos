namespace ProductFeedback.Domain;

// Request and response bodies of /api/products and /api/lookups. JSON uses camelCase (ASP.NET Core web defaults).

/// <summary>
/// Body of <c>POST /api/products</c> and <c>PUT /api/products/{id}</c> (full replacement).
/// <c>category</c>, <c>targetMarket</c> and each of <c>goals</c> are codes from <c>/api/lookups</c>.
/// </summary>
public sealed record ProductRequest(
    string? Name, string? Tagline, string? Description, string? Category, string? TargetMarket,
    IReadOnlyList<string>? Goals, string? WebsiteUrl);

public sealed record ProductResponse(
    Guid Id, Guid OwnerId, string Name, string? Tagline, string? Description, string Category, string TargetMarket,
    IReadOnlyList<string> Goals, string? WebsiteUrl, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary><c>GET /api/products</c>: one page, newest first.</summary>
public sealed record ProductPage(IReadOnlyList<ProductResponse> Items, int Total, int Limit, int Offset);

/// <summary><c>GET /api/lookups</c>: every dropdown list in one response (the web app loads it once).</summary>
public sealed record LookupsResponse(
    IReadOnlyList<LookupItem> Categories, IReadOnlyList<LookupItem> TargetMarkets,
    IReadOnlyList<LookupItem> BusinessGoals, IReadOnlyList<LookupItem> Perspectives);

/// <summary>Data of <c>product.created.v1</c> (schema in contracts/events/schemas).</summary>
public sealed record ProductCreatedV1(
    string ProductId, string OwnerId, string Name, string? Tagline, string Category, string TargetMarket,
    IReadOnlyList<string> Goals, DateTimeOffset CreatedAt);

/// <summary>Event types published by this service.</summary>
public static class ProductEvents
{
    public const string ProductCreated = "product.created.v1";
}
