using System.Globalization;
using Founderos.Common.Configuration;

namespace Notifications.Email;

/// <summary>
/// SMTP settings from <c>SMTP_HOST</c> and <c>SMTP_PORT</c>. Without <c>SMTP_HOST</c>, e-mail is off: in-app
/// notifications still work and no e-mails are queued.
/// </summary>
public sealed class EmailOptions
{
    public const int DefaultPort = 25;
    public const string FromAddress = "no-reply@founderos.local";
    public const string FromName = "FounderOS";

    public string? Host { get; init; }

    public int Port { get; init; } = DefaultPort;

    public bool Enabled => Host is not null;

    /// <summary>Send attempts before a message is marked failed.</summary>
    public int MaxAttempts { get; init; } = 6;

    /// <summary>Wait after the first failure; doubles each time up to <see cref="MaxRetryDelay"/>.</summary>
    public TimeSpan FirstRetryDelay { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromMinutes(5);

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    public int BatchSize { get; init; } = 20;

    public TimeSpan SendTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Reads <c>SMTP_HOST</c> and <c>SMTP_PORT</c>; an invalid port fails at start-up.</summary>
    public static EmailOptions Load(IConfiguration configuration)
    {
        var host = configuration[EnvNames.SmtpHost];
        if (string.IsNullOrWhiteSpace(host)) return new EmailOptions();

        var portText = configuration[EnvNames.SmtpPort];
        var port = DefaultPort;
        if (!string.IsNullOrWhiteSpace(portText)
            && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
        {
            throw new InvalidOperationException(
                $"Invalid configuration for notification: {EnvNames.SmtpPort} must be a port number (1 to 65535).");
        }

        return new EmailOptions { Host = host.Trim(), Port = port };
    }

    /// <summary>Delay before attempt <paramref name="attempts"/> + 1, after <paramref name="attempts"/> failures.</summary>
    public TimeSpan RetryDelay(int attempts)
    {
        var factor = Math.Pow(2, Math.Clamp(attempts - 1, 0, 20));
        var delay = TimeSpan.FromTicks((long)Math.Min(FirstRetryDelay.Ticks * factor, MaxRetryDelay.Ticks));
        return delay;
    }
}
