using System.Security.Claims;
using Founderos.Common.Errors;

namespace Founderos.Common.Auth;

/// <summary>JWT claim names used by FounderOS. Inbound claim mapping is off, so these names are kept as-is.</summary>
public static class FounderosClaims
{
    /// <summary>User id.</summary>
    public const string Subject = "sub";
    /// <summary>One of <see cref="Roles"/>.</summary>
    public const string Role = "role";
    /// <summary>Tenant id.</summary>
    public const string TenantId = "tid";
}

/// <summary>User roles (value of the <c>role</c> claim).</summary>
public static class Roles
{
    /// <summary>Founder.</summary>
    public const string Founder = "Founder";
    /// <summary>Investor.</summary>
    public const string Investor = "Investor";
    /// <summary>Mentor.</summary>
    public const string Mentor = "Mentor";

    /// <summary>All roles.</summary>
    public static readonly IReadOnlyList<string> All = [Founder, Investor, Mentor];
}

/// <summary>Reads FounderOS claims from the authenticated user.</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>The <c>sub</c> claim. Throws a 401-mapped <see cref="AppException"/> if absent.</summary>
    public static string GetUserId(this ClaimsPrincipal user) => Require(user, FounderosClaims.Subject);

    /// <summary>The <c>tid</c> claim. Throws a 401-mapped <see cref="AppException"/> if absent.</summary>
    public static string GetTenantId(this ClaimsPrincipal user) => Require(user, FounderosClaims.TenantId);

    /// <summary>The <c>role</c> claim, or null.</summary>
    public static string? GetRole(this ClaimsPrincipal user) => user.FindFirst(FounderosClaims.Role)?.Value;

    private static string Require(ClaimsPrincipal user, string claim)
    {
        ArgumentNullException.ThrowIfNull(user);
        var value = user.FindFirst(claim)?.Value;
        return string.IsNullOrEmpty(value)
            ? throw new AppException(401, "Unauthorized", $"The token has no '{claim}' claim.")
            : value;
    }
}
