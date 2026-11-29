using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Founderos.Gateway;

/// <summary>
/// Gateway-only settings, read from environment variables. JWT settings come from
/// <see cref="Founderos.Common.Configuration.FounderosSettings"/>.
/// </summary>
public sealed class GatewayOptions
{
    /// <summary>Environment variable names (documented in services/gateway/README.md).</summary>
    public static class Env
    {
        public const string IdentityUrl = "IDENTITY_URL";
        public const string ProductUrl = "PRODUCT_URL";
        public const string AiUrl = "AI_URL";
        public const string NotificationUrl = "NOTIFICATION_URL";
        public const string MatchingUrl = "MATCHING_URL";
        public const string CorsOrigins = "CORS_ORIGINS";
        public const string RateLimitAuthPerMinute = "RATE_LIMIT_AUTH_PER_MINUTE";
        public const string RateLimitApiPerMinute = "RATE_LIMIT_API_PER_MINUTE";
    }

    /// <summary>Used when <c>CORS_ORIGINS</c> is not set: the Vite dev server.</summary>
    public const string DefaultCorsOrigin = "http://localhost:5173";

    /// <summary>Per client IP, for register, login and refresh.</summary>
    public const int DefaultAuthPerMinute = 10;

    /// <summary>Per user (or client IP when anonymous), for every other route.</summary>
    public const int DefaultApiPerMinute = 600;

    /// <summary>Upstream base URL per cluster id (see <see cref="GatewayRoutes"/>).</summary>
    public required IReadOnlyDictionary<string, Uri> Upstreams { get; init; }

    /// <summary>Origins allowed by CORS.</summary>
    public required IReadOnlyList<string> CorsOrigins { get; init; }

    /// <summary>Requests per minute on the auth endpoints, per client IP.</summary>
    public required int AuthPerMinute { get; init; }

    /// <summary>Requests per minute on every other route, per user or client IP.</summary>
    public required int ApiPerMinute { get; init; }

    /// <summary>
    /// Reads and validates the options. Throws <see cref="InvalidOperationException"/> naming every missing or
    /// invalid variable, so a misconfigured container fails at start-up.
    /// </summary>
    public static GatewayOptions Load(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>();

        var upstreams = new Dictionary<string, Uri>();
        foreach (var (cluster, envName) in GatewayRoutes.UpstreamVariables)
        {
            var raw = configuration[envName];
            if (string.IsNullOrWhiteSpace(raw))
            {
                problems.Add($"{envName} is not set");
            }
            else if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                problems.Add($"{envName} must be an absolute http(s) URL");
            }
            else
            {
                upstreams[cluster] = uri;
            }
        }

        var origins = (configuration[Env.CorsOrigins] ?? DefaultCorsOrigin)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (origins.Length == 0) origins = [DefaultCorsOrigin];
        foreach (var origin in origins)
        {
            if (origin == "*" || !Uri.TryCreate(origin, UriKind.Absolute, out _))
            {
                problems.Add($"{Env.CorsOrigins} entry '{origin}' must be an absolute origin such as {DefaultCorsOrigin} (no wildcard)");
            }
        }

        int Limit(string name, int fallback)
        {
            var raw = configuration[name];
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0) return value;
            problems.Add($"{name} must be a positive integer");
            return fallback;
        }

        var auth = Limit(Env.RateLimitAuthPerMinute, DefaultAuthPerMinute);
        var api = Limit(Env.RateLimitApiPerMinute, DefaultApiPerMinute);

        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"Invalid configuration for gateway: {string.Join("; ", problems)}.");
        }

        return new GatewayOptions
        {
            Upstreams = upstreams,
            CorsOrigins = origins,
            AuthPerMinute = auth,
            ApiPerMinute = api,
        };
    }
}
