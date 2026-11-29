using System.Text.RegularExpressions;
using Founderos.Common.Errors;
using ProductFeedback.Data;

namespace ProductFeedback.Domain;

/// <summary>Pure product logic: validation and normalisation. No I/O, so it is unit-tested directly.</summary>
public static partial class ProductRules
{
    public const int MaxName = 120;
    public const int MaxTagline = 160;
    public const int MaxDescription = 4000;
    public const int MaxWebsiteUrl = 300;
    public const int MaxGoals = 5;

    /// <summary>A validated and normalised <see cref="ProductRequest"/>.</summary>
    public sealed record ValidProduct(
        string Name, string? Tagline, string? Description, string Category, string TargetMarket,
        IReadOnlyList<string> Goals, string? WebsiteUrl);

    /// <summary>
    /// Validates the request and returns normalised values. Throws <see cref="ValidationException"/> listing every
    /// problem. Text is trimmed (name and tagline also collapse inner whitespace); empty optional text becomes null.
    /// Lookup codes are matched case-insensitively and stored in their canonical spelling. Duplicate goals are dropped.
    /// </summary>
    public static ValidProduct Validate(ProductRequest? request)
    {
        if (request is null) throw new ValidationException("body", "A JSON body is required.");
        var errors = new Errors();

        var name = Text(request.Name, MaxName, "name", errors);
        if (name is null) errors.Add("name", "Name is required.");
        var tagline = Text(request.Tagline, MaxTagline, "tagline", errors);
        var description = Text(request.Description, MaxDescription, "description", errors, collapseWhitespace: false);

        var category = Code(Lookups.Categories, request.Category, "category", Lookups.CategoriesName, errors);
        var targetMarket = Code(Lookups.TargetMarkets, request.TargetMarket, "targetMarket", Lookups.TargetMarketsName, errors);

        var goals = new List<string>();
        var raw = request.Goals ?? [];
        for (var i = 0; i < raw.Count; i++)
        {
            var code = Lookups.Match(Lookups.BusinessGoals, raw[i]);
            if (code is null)
            {
                errors.Add($"goals[{i}]", $"Unknown business goal. Use a code from /api/lookups/{Lookups.BusinessGoalsName}.");
            }
            else if (!goals.Contains(code))
            {
                goals.Add(code);
            }
        }
        if (goals.Count > MaxGoals) errors.Add("goals", $"At most {MaxGoals} goals.");

        var websiteUrl = Url(request.WebsiteUrl, errors);

        errors.ThrowIfAny();
        return new ValidProduct(name!, tagline, description, category!, targetMarket!, goals, websiteUrl);
    }

    /// <summary>Writes validated values into <paramref name="product"/> and stamps <c>UpdatedAt</c>.</summary>
    public static void Apply(ValidProduct v, Product product, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(product);
        product.Name = v.Name;
        product.Tagline = v.Tagline;
        product.Description = v.Description;
        product.Category = v.Category;
        product.TargetMarket = v.TargetMarket;
        product.Goals = [.. v.Goals];
        product.WebsiteUrl = v.WebsiteUrl;
        product.UpdatedAt = Truncate(now);
    }

    /// <summary>PostgreSQL stores microseconds; truncate so the response, the event and later reads agree.</summary>
    public static DateTimeOffset Truncate(DateTimeOffset t) => t.AddTicks(-(t.Ticks % 10));

    public static ProductResponse ToResponse(Product p) => new(
        p.Id, p.OwnerId, p.Name, p.Tagline, p.Description, p.Category, p.TargetMarket, p.Goals, p.WebsiteUrl,
        p.CreatedAt, p.UpdatedAt);

    public static ProductCreatedV1 ToCreatedEvent(Product p) => new(
        p.Id.ToString(), p.OwnerId.ToString(), p.Name, p.Tagline, p.Category, p.TargetMarket, p.Goals, p.CreatedAt);

    private static string? Code(IReadOnlyList<LookupItem> list, string? value, string field, string listName, Errors errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(field, "Required.");
            return null;
        }
        var code = Lookups.Match(list, value);
        if (code is null) errors.Add(field, $"Unknown value. Use a code from /api/lookups/{listName}.");
        return code;
    }

    private static string? Url(string? value, Errors errors)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.Length > MaxWebsiteUrl)
        {
            errors.Add("websiteUrl", $"Must be at most {MaxWebsiteUrl} characters.");
            return null;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
        {
            errors.Add("websiteUrl", "Must be an absolute http or https URL.");
            return null;
        }
        return text;
    }

    /// <summary>Trims (and by default collapses inner whitespace); empty becomes null.</summary>
    private static string? Text(string? value, int max, string field, Errors errors, bool collapseWhitespace = true)
    {
        if (value is null) return null;
        var text = collapseWhitespace ? Whitespace().Replace(value.Trim(), " ") : value.Trim();
        if (text.Length == 0) return null;
        if (text.Length > max) errors.Add(field, $"Must be at most {max} characters.");
        return text;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <summary>Collects validation errors per field.</summary>
internal sealed class Errors
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
        if (!list.Contains(message)) list.Add(message);
    }

    public void ThrowIfAny()
    {
        if (_errors.Count > 0)
        {
            throw new ValidationException(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }
    }
}
