using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Founderos.Common.Auth;

namespace IdentityProfile.Domain;

/// <summary>Validation and normalisation of registration and login input, and refresh-token helpers.</summary>
public static class AuthRules
{
    public const int MinPassword = 8;
    public const int MaxPassword = 128;
    public const int MaxEmail = 254;
    public const int MaxDisplayName = 100;

    /// <summary>Refresh-token lifetime (CLAUDE.md: 7 days).</summary>
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    /// <summary>Normalised registration input.</summary>
    public sealed record Registration(string Email, string NormalizedEmail, string Password, string DisplayName, string Role);

    /// <summary>Validates a registration; throws <see cref="Founderos.Common.Errors.ValidationException"/> listing every problem.</summary>
    public static Registration ValidateRegistration(RegisterRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Errors();

        var email = request.Email?.Trim() ?? string.Empty;
        if (!IsValidEmail(email)) errors.Add("email", "A valid e-mail address is required.");

        var password = request.Password ?? string.Empty;
        if (password.Length < MinPassword || password.Length > MaxPassword)
        {
            errors.Add("password", $"Password must be {MinPassword} to {MaxPassword} characters long.");
        }

        var displayName = NormalizeDisplayName(request.DisplayName, errors, "displayName");

        var role = Roles.All.FirstOrDefault(r => string.Equals(r, request.Role?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (role is null) errors.Add("role", $"Role must be one of: {string.Join(", ", Roles.All)}.");

        errors.ThrowIfAny();
        return new Registration(email, NormalizeEmail(email), password, displayName!, role!);
    }

    /// <summary>Lower-case, trimmed e-mail used for uniqueness and look-ups.</summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static bool IsValidEmail(string email)
    {
        if (email.Length is 0 or > MaxEmail || email.Any(char.IsWhiteSpace)) return false;
        try
        {
            var parsed = new MailAddress(email);
            return parsed.Address == email && parsed.Host.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    internal static string? NormalizeDisplayName(string? value, Errors errors, string field)
    {
        var name = ProfileRules.Text(value, MaxDisplayName, field, errors);
        if (name is null) errors.Add(field, "Display name is required.");
        return name;
    }

    /// <summary>A new random refresh token (256 bits, base64url).</summary>
    public static string NewRefreshToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>SHA-256 of the token as lower-case hex. Only the hash is stored.</summary>
    public static string HashRefreshToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
