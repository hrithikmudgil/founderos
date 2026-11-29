using System.Text.RegularExpressions;
using Founderos.Common.Auth;
using Founderos.Common.Errors;
using IdentityProfile.Data;

namespace IdentityProfile.Domain;

/// <summary>
/// Pure profile logic: validation, normalisation and completeness. No I/O, so it is unit-tested directly.
/// </summary>
public static partial class ProfileRules
{
    public const int MaxCity = 80;
    public const int MaxBio = 2000;
    public const int MaxStartupName = 120;
    public const int MaxSector = 60;
    public const int MaxListItems = 20;
    public const int MaxListItem = 60;
    public const int MaxTeamSize = 100_000;

    /// <summary>
    /// Allowed startup stages (lower case). Founders pick one, investors pick any number. Shared with
    /// matching-network through <c>identity.profile-updated.v1</c>.
    /// </summary>
    public static readonly IReadOnlyList<string> AllowedStages =
        ["idea", "mvp", "pre-seed", "seed", "series-a", "series-b", "growth"];

    /// <summary>
    /// Validates <paramref name="request"/> for a user with <paramref name="role"/> and writes the normalised
    /// values into <paramref name="profile"/> (full replacement of the role's fields). Returns the normalised
    /// display name, or null if it was not sent. Throws <see cref="ValidationException"/> with every problem.
    /// </summary>
    public static string? Apply(UpdateProfileRequest request, string role, Profile profile, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(profile);
        var errors = new Errors();

        string? displayName = null;
        if (request.DisplayName is not null)
        {
            displayName = AuthRules.NormalizeDisplayName(request.DisplayName, errors, "displayName");
        }

        var city = Text(request.City, MaxCity, "city", errors);
        var bio = Text(request.Bio, MaxBio, "bio", errors, collapseWhitespace: false);

        FounderSection? founder = null;
        InvestorSection? investor = null;
        switch (role)
        {
            case Roles.Founder:
                if (request.Investor is not null) errors.Add("investor", "Only investors can have an investor section.");
                founder = NormalizeFounder(request.Founder, errors);
                break;
            case Roles.Investor:
                if (request.Founder is not null) errors.Add("founder", "Only founders can have a founder section.");
                investor = NormalizeInvestor(request.Investor, errors);
                break;
            default:
                if (request.Founder is not null) errors.Add("founder", "Only founders can have a founder section.");
                if (request.Investor is not null) errors.Add("investor", "Only investors can have an investor section.");
                break;
        }

        errors.ThrowIfAny();

        profile.Role = role;
        profile.City = city;
        profile.Bio = bio;
        profile.StartupName = founder?.StartupName;
        profile.Sector = founder?.Sector;
        profile.Stage = founder?.Stage;
        profile.TeamSize = founder?.TeamSize;
        profile.Offers = [.. founder?.Offers ?? []];
        profile.Asks = [.. founder?.Asks ?? []];
        profile.Sectors = [.. investor?.Sectors ?? []];
        profile.Stages = [.. investor?.Stages ?? []];
        profile.TicketMin = investor?.TicketMin;
        profile.TicketMax = investor?.TicketMax;
        profile.Geographies = [.. investor?.Geographies ?? []];
        profile.Completeness = Completeness(profile);
        // PostgreSQL stores microseconds; truncate so the response, the event and later reads agree.
        profile.UpdatedAt = now.AddTicks(-(now.Ticks % 10));
        return displayName;
    }

    /// <summary>
    /// Percentage (0 to 100, rounded) of the role's fields that are filled. Founder: startup name, sector, stage,
    /// city, team size, bio, at least one offer, at least one ask. Investor: sectors, stages, ticket range
    /// (both ends), geographies, city, bio. Mentor: city, bio. Feeds the readiness score (C-02, 20 %).
    /// </summary>
    public static int Completeness(Profile p)
    {
        ArgumentNullException.ThrowIfNull(p);
        bool[] parts = p.Role switch
        {
            Roles.Founder =>
            [
                Has(p.StartupName), Has(p.Sector), Has(p.Stage), Has(p.City), p.TeamSize is > 0, Has(p.Bio),
                p.Offers.Count > 0, p.Asks.Count > 0,
            ],
            Roles.Investor =>
            [
                p.Sectors.Count > 0, p.Stages.Count > 0, p.TicketMin is not null && p.TicketMax is not null,
                p.Geographies.Count > 0, Has(p.City), Has(p.Bio),
            ],
            _ => [Has(p.City), Has(p.Bio)],
        };
        var filled = parts.Count(x => x);
        return (int)Math.Round(100.0 * filled / parts.Length, MidpointRounding.AwayFromZero);
    }

    /// <summary>Profile as returned by the API.</summary>
    public static ProfileResponse ToResponse(Profile p, string displayName) => new(
        p.UserId, p.Role, displayName, p.City, p.Bio,
        p.Role == Roles.Founder ? new FounderSection(p.StartupName, p.Sector, p.Stage, p.TeamSize, p.Offers, p.Asks) : null,
        p.Role == Roles.Investor ? new InvestorSection(p.Sectors, p.Stages, p.TicketMin, p.TicketMax, p.Geographies) : null,
        p.Completeness, p.UpdatedAt);

    /// <summary>The public projection published as <c>identity.profile-updated.v1</c>.</summary>
    public static ProfileUpdatedV1 ToEvent(Profile p, string displayName) => new(
        p.UserId.ToString(), p.Role, displayName, p.City, p.Bio,
        p.StartupName, p.Sector, p.Stage, p.TeamSize, p.Offers, p.Asks,
        p.Sectors, p.Stages, p.TicketMin, p.TicketMax, p.Geographies,
        p.Completeness, p.UpdatedAt);

    private static FounderSection? NormalizeFounder(FounderSection? s, Errors errors)
    {
        if (s is null) return null;
        var startupName = Text(s.StartupName, MaxStartupName, "founder.startupName", errors);
        var sector = Text(s.Sector, MaxSector, "founder.sector", errors);
        var stage = Stage(s.Stage, "founder.stage", errors);
        if (s.TeamSize is < 1 or > MaxTeamSize)
        {
            errors.Add("founder.teamSize", $"Team size must be between 1 and {MaxTeamSize}.");
        }
        var offers = List(s.Offers, "founder.offers", errors);
        var asks = List(s.Asks, "founder.asks", errors);
        return new FounderSection(startupName, sector, stage, s.TeamSize, offers, asks);
    }

    private static InvestorSection? NormalizeInvestor(InvestorSection? s, Errors errors)
    {
        if (s is null) return null;
        var sectors = List(s.Sectors, "investor.sectors", errors, MaxSector);
        var stages = List(s.Stages, "investor.stages", errors)
            .Select((x, i) => Stage(x, $"investor.stages[{i}]", errors)!)
            .Where(x => x is not null)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (s.TicketMin is < 0) errors.Add("investor.ticketMin", "Ticket size cannot be negative.");
        if (s.TicketMax is < 0) errors.Add("investor.ticketMax", "Ticket size cannot be negative.");
        if (s.TicketMin is { } min && s.TicketMax is { } max && min > max)
        {
            errors.Add("investor.ticketMax", "ticketMax must be greater than or equal to ticketMin.");
        }
        var geographies = List(s.Geographies, "investor.geographies", errors);
        return new InvestorSection(sectors, stages, s.TicketMin, s.TicketMax, geographies);
    }

    private static string? Stage(string? value, string field, Errors errors)
    {
        var text = Text(value, 40, field, errors);
        if (text is null) return null;
        var stage = text.ToLowerInvariant().Replace(' ', '-');
        if (!AllowedStages.Contains(stage))
        {
            errors.Add(field, $"Stage must be one of: {string.Join(", ", AllowedStages)}.");
            return null;
        }
        return stage;
    }

    /// <summary>Trims (and by default collapses inner whitespace); empty becomes null.</summary>
    internal static string? Text(string? value, int max, string field, Errors errors, bool collapseWhitespace = true)
    {
        if (value is null) return null;
        var text = collapseWhitespace ? Whitespace().Replace(value.Trim(), " ") : value.Trim();
        if (text.Length == 0) return null;
        if (text.Length > max) errors.Add(field, $"Must be at most {max} characters.");
        return text;
    }

    /// <summary>Normalises each item, drops empty ones and duplicates (case-insensitive, first spelling wins).</summary>
    private static List<string> List(IReadOnlyList<string>? values, string field, Errors errors, int maxItem = MaxListItem)
    {
        if (values is null) return [];
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in values)
        {
            var item = Text(raw, maxItem, field, errors);
            if (item is not null && seen.Add(item)) result.Add(item);
        }
        if (result.Count > MaxListItems) errors.Add(field, $"At most {MaxListItems} items.");
        return result;
    }

    private static bool Has(string? s) => !string.IsNullOrWhiteSpace(s);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <summary>Collects validation errors per field (first message per field is enough for the UI, but all are kept).</summary>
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
