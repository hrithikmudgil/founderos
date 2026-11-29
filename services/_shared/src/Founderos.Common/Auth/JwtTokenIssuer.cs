using System.Security.Claims;
using Founderos.Common.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Founderos.Common.Auth;

/// <summary>
/// Creates HS256 access tokens with the FounderOS claims. Used by identity-profile and by tests;
/// other services only validate.
/// </summary>
public sealed class JwtTokenIssuer(FounderosSettings settings, TimeProvider? time = null)
{
    /// <summary>Access token lifetime (CLAUDE.md: 15 minutes).</summary>
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SigningCredentials _credentials = new(JwtSetup.SigningKey(settings), SecurityAlgorithms.HmacSha256);

    /// <summary>Creates a signed access token for the user.</summary>
    public string CreateAccessToken(string userId, string role, string tenantId, TimeSpan? lifetime = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        var now = _time.GetUtcNow().UtcDateTime;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.JwtIssuer,
            Audience = settings.JwtAudience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + (lifetime ?? AccessTokenLifetime),
            SigningCredentials = _credentials,
            Claims = new Dictionary<string, object>
            {
                [FounderosClaims.Subject] = userId,
                [FounderosClaims.Role] = role,
                [FounderosClaims.TenantId] = tenantId,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            },
        };
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }
}
