using System.Text;
using Founderos.Common.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Founderos.Common.Auth;

/// <summary>JWT bearer validation shared by the gateway and every service (same issuer, audience and key).</summary>
public static class JwtSetup
{
    /// <summary>Allowed difference between server clocks.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    /// <summary>The symmetric HS256 key built from <c>JWT_SIGNING_KEY</c>.</summary>
    public static SymmetricSecurityKey SigningKey(FounderosSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.JwtSigningKey));
    }

    /// <summary>Validation rules: issuer, audience, lifetime and signature are all checked; only HS256 is accepted.</summary>
    public static TokenValidationParameters ValidationParameters(FounderosSettings settings) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = settings.JwtIssuer,
        ValidateAudience = true,
        ValidAudience = settings.JwtAudience,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = SigningKey(settings),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = ClockSkew,
        NameClaimType = FounderosClaims.Subject,
        RoleClaimType = FounderosClaims.Role,
    };

    /// <summary>
    /// Registers JWT bearer authentication as the default scheme, plus authorization.
    /// Endpoints still need <c>RequireAuthorization()</c> (or a fallback policy) to be protected.
    /// </summary>
    public static IServiceCollection AddFounderosJwt(this IServiceCollection services, FounderosSettings settings)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = ValidationParameters(settings);
            });
        services.AddAuthorization();
        return services;
    }
}
