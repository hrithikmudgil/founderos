using Founderos.Common.Auth;

namespace Notifications.Domain;

/// <summary>Text of a notification and of its e-mail.</summary>
public sealed record MessageContent(string Title, string Body, string EmailSubject, string EmailText);

/// <summary>The welcome message after registration, with a next step that fits the role.</summary>
public static class WelcomeMessage
{
    public const int MaxNameLength = 100;

    public static MessageContent For(string? displayName, string? role)
    {
        var name = CleanName(displayName);
        var title = name is null ? "Welcome to FounderOS!" : $"Welcome to FounderOS, {name}!";
        var body = NextStep(role);
        var greeting = name is null ? "Hello," : $"Hello {name},";

        var email = string.Join('\n',
            greeting,
            "",
            "your FounderOS account is ready.",
            "",
            body,
            "",
            "You can find this message and future updates under Notifications in the app.",
            "",
            "The FounderOS team");

        return new MessageContent(title, body, title, email);
    }

    /// <summary>The role-specific first step (unknown or missing roles get the generic one).</summary>
    public static string NextStep(string? role) => role?.Trim() switch
    {
        var r when string.Equals(r, Roles.Founder, StringComparison.OrdinalIgnoreCase) =>
            "Start by completing your profile with your Offers and Asks, then add your first product and choose the "
            + "perspectives it should be judged from. That is what we use to match you with investors and other founders.",
        var r when string.Equals(r, Roles.Investor, StringComparison.OrdinalIgnoreCase) =>
            "Start by completing your investor profile (sectors, stages, ticket range and geographies), so founders "
            + "who fit your thesis can find you.",
        var r when string.Equals(r, Roles.Mentor, StringComparison.OrdinalIgnoreCase) =>
            "Start by completing your profile, so founders can ask you for structured feedback on their products.",
        _ => "Start by completing your profile, so the right people can find you.",
    };

    /// <summary>Trims, collapses whitespace, drops control characters and caps the length; null if nothing is left.</summary>
    internal static string? CleanName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return null;
        var parts = displayName
            .Where(c => !char.IsControl(c) || char.IsWhiteSpace(c))
            .ToArray();
        var cleaned = string.Join(' ', new string(parts).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length == 0) return null;
        return cleaned.Length <= MaxNameLength ? cleaned : cleaned[..MaxNameLength].TrimEnd();
    }
}
