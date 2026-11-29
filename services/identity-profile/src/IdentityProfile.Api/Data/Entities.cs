namespace IdentityProfile.Data;

/// <summary>A tenant: the private workspace of one account. Registration creates one per user.</summary>
public sealed class Tenant
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A user account. E-mail is unique across the platform (login is by e-mail).</summary>
public sealed class User
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }

    /// <summary>E-mail as entered (trimmed).</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Lower-case e-mail, unique; used for look-ups.</summary>
    public string NormalizedEmail { get; set; } = string.Empty;

    /// <summary>ASP.NET Core Identity password hash (PBKDF2).</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>One of <see cref="Founderos.Common.Auth.Roles"/>.</summary>
    public string Role { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// A refresh token. Only a SHA-256 hash of the token is stored. Each refresh revokes the used token and issues
/// a new one (rotation); using a revoked token again revokes every active token of the user.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ReplacedById { get; set; }
}

/// <summary>
/// Profile of a user (one row per user, created at registration). Founder and investor fields share one row;
/// only the fields of the user's role are filled. Private to the tenant; a public projection is published as
/// <c>identity.profile-updated.v1</c>.
/// </summary>
public sealed class Profile
{
    public Guid UserId { get; set; }
    public Guid TenantId { get; set; }
    public string Role { get; set; } = string.Empty;

    // Common
    public string? City { get; set; }
    public string? Bio { get; set; }

    // Founder
    public string? StartupName { get; set; }
    public string? Sector { get; set; }
    public string? Stage { get; set; }
    public int? TeamSize { get; set; }
    public List<string> Offers { get; set; } = [];
    public List<string> Asks { get; set; } = [];

    // Investor
    public List<string> Sectors { get; set; } = [];
    public List<string> Stages { get; set; } = [];
    public long? TicketMin { get; set; }
    public long? TicketMax { get; set; }
    public List<string> Geographies { get; set; } = [];

    /// <summary>0 to 100, see <see cref="Domain.ProfileRules.Completeness"/>.</summary>
    public int Completeness { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
