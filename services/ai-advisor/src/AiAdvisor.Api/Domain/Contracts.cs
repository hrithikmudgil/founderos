namespace AiAdvisor.Domain;

// Request and response bodies of /api/ai/analyses. JSON uses camelCase (ASP.NET Core web defaults).

/// <summary>
/// Body of <c>POST /api/ai/analyses</c>. The caller sends the product fields (the web app has them from
/// <c>/api/products</c>), because ai-advisor never reads another service's database. <c>category</c>,
/// <c>targetMarket</c> and <c>goals</c> are codes from <c>/api/lookups</c>; <c>perspectives</c> defaults to all five.
/// </summary>
public sealed record AnalysisRequest(
    Guid? ProductId, string? Name, string? Tagline, string? Description, string? Category, string? TargetMarket,
    IReadOnlyList<string>? Goals, IReadOnlyList<string>? Perspectives);

/// <summary>
/// The validated, normalised input that providers see and that the result cache is keyed by. Two requests that
/// differ only in whitespace, letter case of codes or the order of goals and perspectives give the same input.
/// </summary>
public sealed record AnalysisInput(
    string Name, string? Tagline, string Description, string Category, string TargetMarket,
    IReadOnlyList<string> Goals, IReadOnlyList<string> Perspectives);

/// <summary>What a provider returns: an overall summary, a market summary and advice for each requested perspective.</summary>
public sealed record AnalysisResult(string Summary, string MarketSummary, IReadOnlyList<PerspectiveAnalysis> Perspectives);

/// <summary>Suggested changes and betterment techniques for one perspective (codes as in <c>/api/lookups/perspectives</c>).</summary>
public sealed record PerspectiveAnalysis(string Perspective, IReadOnlyList<string> SuggestedChanges, IReadOnlyList<string> Techniques);

/// <summary>
/// Body of <c>GET /api/ai/analyses/{id}</c> (and of the <c>POST</c> response). <c>provider</c> names the provider that
/// produced the result (<c>rules</c>, <c>mock</c>; <c>gemini</c> from B-05); <c>cached</c> is true when it came from
/// the result cache.
/// </summary>
public sealed record AnalysisJobResponse(
    Guid Id, string Status, Guid? ProductId, string? Provider, bool Cached,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt, AnalysisResult? Result, string? Error);

/// <summary>Values of <see cref="AnalysisJobResponse.Status"/>.</summary>
public static class JobStatus
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Failed = "failed";
}

/// <summary>The Tier 1 perspective codes, in display order (same list as product-feedback's <c>/api/lookups/perspectives</c>).</summary>
public static class Perspectives
{
    public const string Design = "design";
    public const string Technical = "technical";
    public const string Price = "price";
    public const string Sustainability = "sustainability";
    public const string Investor = "investor";

    public static readonly IReadOnlyList<string> All = [Design, Technical, Price, Sustainability, Investor];
}
