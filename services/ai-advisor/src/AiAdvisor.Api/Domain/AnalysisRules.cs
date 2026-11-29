using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Founderos.Common.Errors;

namespace AiAdvisor.Domain;

/// <summary>Validation and normalisation of <see cref="AnalysisRequest"/>, and the hash the result cache is keyed by.</summary>
public static partial class AnalysisRules
{
    public const int MaxName = 120;
    public const int MaxTagline = 160;
    public const int MinDescription = 20;
    public const int MaxDescription = 4000;
    public const int MaxCode = 60;
    public const int MaxGoals = 10;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>
    /// Validates the request and returns the normalised input: text trimmed with runs of whitespace collapsed to one
    /// space, codes lower-cased, goals de-duplicated and sorted, perspectives de-duplicated in display order.
    /// Unknown category, market and goal codes are accepted (new codes may appear within v1); unknown perspectives
    /// are not, because providers only know the five Tier 1 perspectives. Throws <see cref="ValidationException"/> (400).
    /// </summary>
    public static AnalysisInput Normalize(AnalysisRequest? request)
    {
        if (request is null) throw new ValidationException("body", "A JSON body is required.");
        var errors = new Dictionary<string, string[]>();

        var name = Text(request.Name);
        if (name is null) errors["name"] = ["Required."];
        else if (name.Length > MaxName) errors["name"] = [$"At most {MaxName} characters."];

        var tagline = Text(request.Tagline);
        if (tagline is { Length: > MaxTagline }) errors["tagline"] = [$"At most {MaxTagline} characters."];

        var description = Text(request.Description);
        if (description is null) errors["description"] = ["Required."];
        else if (description.Length is < MinDescription or > MaxDescription)
        {
            errors["description"] = [$"Must be {MinDescription} to {MaxDescription} characters."];
        }

        var category = Code(request.Category, "category", errors);
        var market = Code(request.TargetMarket, "targetMarket", errors);

        var goals = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var g in request.Goals ?? [])
        {
            var code = Code(g, "goals", errors);
            if (code is not null) goals.Add(code);
        }
        if (goals.Count > MaxGoals) errors["goals"] = [$"At most {MaxGoals} goals."];

        var requested = (request.Perspectives ?? []).Select(p => p?.Trim().ToLowerInvariant()).ToList();
        var unknown = requested.Where(p => p is null || !Perspectives.All.Contains(p)).ToList();
        if (unknown.Count > 0)
        {
            errors["perspectives"] = [$"Unknown perspective. Use any of: {string.Join(", ", Perspectives.All)}."];
        }
        var perspectives = requested.Count == 0
            ? Perspectives.All
            : Perspectives.All.Where(requested.Contains).ToList();

        if (errors.Count > 0) throw new ValidationException(errors);
        return new AnalysisInput(name!, tagline, description!, category!, market!, [.. goals], perspectives);
    }

    /// <summary>SHA-256 (lower-case hex) of the normalised input. Same input, same hash, on every machine.</summary>
    public static string Hash(AnalysisInput input) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));

    private static string? Text(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return Whitespace().Replace(value.Trim(), " ");
    }

    private static string? Code(string? value, string field, Dictionary<string, string[]> errors)
    {
        var code = value?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(code))
        {
            errors[field] = ["Required."];
            return null;
        }
        if (code.Length > MaxCode || !CodePattern().IsMatch(code))
        {
            errors[field] = ["Must be a lookup code such as 'saas' or 'b2b-smb' (see /api/lookups)."];
            return null;
        }
        return code;
    }
}
