namespace ProductFeedback.Domain;

/// <summary>One entry of a dropdown list. <see cref="Code"/> is stored and sent in events; <see cref="Label"/> is shown.</summary>
public sealed record LookupItem(string Code, string Label, string? Description = null);

/// <summary>
/// The fixed dropdown lists of "Add your product" (journey steps 5 to 7) and the feedback perspectives (step 9).
/// They live in code, not in the database: they change only with a release, and other services (ai-advisor,
/// matching-network) receive the same codes in <c>product.created.v1</c>. Adding an entry is backward compatible;
/// renaming or removing a code is a contract change.
/// </summary>
public static class Lookups
{
    public const string CategoriesName = "categories";
    public const string TargetMarketsName = "target-markets";
    public const string BusinessGoalsName = "business-goals";
    public const string PerspectivesName = "perspectives";

    public static readonly IReadOnlyList<LookupItem> Categories =
    [
        new("agritech", "AgriTech"),
        new("cleantech", "CleanTech and energy"),
        new("consumer-goods", "Consumer goods"),
        new("ecommerce", "E-commerce and retail"),
        new("edtech", "EdTech"),
        new("fintech", "FinTech"),
        new("foodtech", "Food and beverage"),
        new("hardware-iot", "Hardware and IoT"),
        new("healthtech", "HealthTech"),
        new("logistics", "Logistics and mobility"),
        new("marketplace", "Marketplace"),
        new("media", "Media and entertainment"),
        new("saas", "SaaS and developer tools"),
        new("social-impact", "Social impact"),
        new("other", "Other"),
    ];

    public static readonly IReadOnlyList<LookupItem> TargetMarkets =
    [
        new("b2c", "Consumers (B2C)"),
        new("d2c", "Direct to consumer brand (D2C)"),
        new("b2b-smb", "Small and medium businesses (B2B SMB)"),
        new("b2b-enterprise", "Enterprises (B2B enterprise)"),
        new("b2b2c", "Businesses that serve consumers (B2B2C)"),
        new("b2g", "Government and public sector (B2G)"),
        new("rural", "Rural and Bharat markets"),
        new("global", "Global or export markets"),
    ];

    public static readonly IReadOnlyList<LookupItem> BusinessGoals =
    [
        new("validate-idea", "Validate the idea"),
        new("first-customers", "Find the first customers"),
        new("improve-product", "Improve the product"),
        new("grow-revenue", "Grow revenue"),
        new("raise-funding", "Raise funding"),
        new("find-cofounder", "Find a co-founder"),
        new("find-partners", "Find partners or distributors"),
        new("expand-markets", "Expand to new markets"),
        new("reduce-costs", "Reduce costs and extend runway"),
    ];

    /// <summary>Tier 1 perspectives (docs/product-brief.md). Customer, market, regulatory and mentor are Tier 2 or later.</summary>
    public static readonly IReadOnlyList<LookupItem> Perspectives =
    [
        new("design", "Design", "Is it usable and appealing?"),
        new("technical", "Technical", "Is it feasible and scalable?"),
        new("price", "Price and financial", "Will the finances survive?"),
        new("sustainability", "Sustainability", "Is it viable long term?"),
        new("investor", "Investor", "Would an investor fund me today?"),
    ];

    /// <summary>All lists by their public name (path segment of <c>/api/lookups/{name}</c>).</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<LookupItem>> ByName =
        new Dictionary<string, IReadOnlyList<LookupItem>>(StringComparer.OrdinalIgnoreCase)
        {
            [CategoriesName] = Categories,
            [TargetMarketsName] = TargetMarkets,
            [BusinessGoalsName] = BusinessGoals,
            [PerspectivesName] = Perspectives,
        };

    /// <summary>
    /// Returns the canonical code for <paramref name="value"/> if it is a code of <paramref name="list"/>
    /// (case-insensitive, surrounding spaces ignored), otherwise null.
    /// </summary>
    public static string? Match(IReadOnlyList<LookupItem> list, string? value)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return list.FirstOrDefault(i => string.Equals(i.Code, trimmed, StringComparison.OrdinalIgnoreCase))?.Code;
    }
}
