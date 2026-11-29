namespace IdentityProfile.Domain;

// Request and response bodies of /api/identity. JSON uses camelCase (ASP.NET Core web defaults).

public sealed record RegisterRequest(string? Email, string? Password, string? DisplayName, string? Role);

public sealed record LoginRequest(string? Email, string? Password);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record MeResponse(
    Guid UserId, Guid TenantId, string Email, string DisplayName, string Role, DateTimeOffset CreatedAt);

/// <summary>Returned by register (with 201), login and refresh.</summary>
public sealed record AuthResponse(
    string AccessToken, string RefreshToken, int ExpiresIn, string TokenType, MeResponse User);

public sealed record FounderSection(
    string? StartupName, string? Sector, string? Stage, int? TeamSize,
    IReadOnlyList<string>? Offers, IReadOnlyList<string>? Asks);

public sealed record InvestorSection(
    IReadOnlyList<string>? Sectors, IReadOnlyList<string>? Stages,
    long? TicketMin, long? TicketMax, IReadOnlyList<string>? Geographies);

/// <summary>
/// <c>PUT /api/identity/profile</c>: replaces the profile. <c>founder</c> is only allowed for founders and
/// <c>investor</c> only for investors; mentors send the common fields only.
/// </summary>
public sealed record UpdateProfileRequest(
    string? DisplayName, string? City, string? Bio, FounderSection? Founder, InvestorSection? Investor);

/// <summary><c>GET /api/identity/profile</c>. The section of the other role is null.</summary>
public sealed record ProfileResponse(
    Guid UserId, string Role, string DisplayName, string? City, string? Bio,
    FounderSection? Founder, InvestorSection? Investor, int Completeness, DateTimeOffset UpdatedAt);

/// <summary>Data of <c>identity.user-registered.v1</c> (schema in contracts/events/schemas).</summary>
public sealed record UserRegisteredV1(string UserId, string Email, string DisplayName, string Role);

/// <summary>
/// Data of <c>identity.profile-updated.v1</c>: the public, cross-tenant projection used by matching-network
/// (ADR-0001). Flat; fields of the other role are null or empty. Never contains the e-mail address.
/// </summary>
public sealed record ProfileUpdatedV1(
    string UserId, string Role, string DisplayName, string? City, string? Bio,
    string? StartupName, string? Sector, string? Stage, int? TeamSize,
    IReadOnlyList<string> Offers, IReadOnlyList<string> Asks,
    IReadOnlyList<string> Sectors, IReadOnlyList<string> Stages,
    long? TicketMin, long? TicketMax, IReadOnlyList<string> Geographies,
    int Completeness, DateTimeOffset UpdatedAt);

/// <summary>Event types published by this service.</summary>
public static class IdentityEvents
{
    public const string UserRegistered = "identity.user-registered.v1";
    public const string ProfileUpdated = "identity.profile-updated.v1";
}
