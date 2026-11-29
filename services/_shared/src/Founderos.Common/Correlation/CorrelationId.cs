using System.Text.RegularExpressions;

namespace Founderos.Common.Correlation;

/// <summary>
/// The correlation id of the current request or event, flowing with async calls. Set by
/// <see cref="CorrelationIdMiddleware"/> for HTTP requests and by the event consumer for messages; read by the
/// outbox writer, the outgoing HTTP handler and log scopes.
/// </summary>
public static partial class CorrelationId
{
    /// <summary>HTTP header name.</summary>
    public const string HeaderName = "X-Correlation-Id";

    /// <summary>Key of the value in log scopes (appears as <c>CorrelationId</c> in JSON logs).</summary>
    public const string LogKey = "CorrelationId";

    private static readonly AsyncLocal<string?> CurrentValue = new();

    /// <summary>The current correlation id, or null outside a request or event.</summary>
    public static string? Current
    {
        get => CurrentValue.Value;
        set => CurrentValue.Value = value;
    }

    /// <summary>Creates a new id (a UUID in the 36-character form).</summary>
    public static string New() => Guid.NewGuid().ToString("D");

    /// <summary>
    /// True when <paramref name="value"/> is acceptable from a client: 1 to 128 characters of letters,
    /// digits, <c>-</c>, <c>_</c>, <c>.</c> or <c>:</c>. Anything else is replaced, so logs cannot be forged.
    /// </summary>
    public static bool IsValid(string? value) => value is not null && ValidPattern().IsMatch(value);

    [GeneratedRegex("^[A-Za-z0-9._:-]{1,128}$")]
    private static partial Regex ValidPattern();
}
