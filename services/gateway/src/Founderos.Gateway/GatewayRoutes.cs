using Yarp.ReverseProxy.Configuration;

namespace Founderos.Gateway;

/// <summary>
/// The public route table (CLAUDE.md, "Gateway routes"). Paths are forwarded unchanged, so a service maps the
/// full public path, for example <c>/api/notifications</c>.
/// </summary>
public static class GatewayRoutes
{
    /// <summary>YARP authorization policy names.</summary>
    public static class Auth
    {
        /// <summary>A valid JWT is required (the default ASP.NET Core policy).</summary>
        public const string Authenticated = "default";
        /// <summary>No token required; an invalid token is still rejected (<see cref="RejectInvalidTokenMiddleware"/>).</summary>
        public const string Anonymous = "anonymous";
    }

    /// <summary>Rate limiter policy names (see <see cref="GatewayRateLimiting"/>).</summary>
    public static class Limits
    {
        /// <summary>Register, login and refresh: strict, per client IP.</summary>
        public const string Auth = "auth";
        /// <summary>Everything else: per user, or per client IP when anonymous.</summary>
        public const string Api = "api";
    }

    public const string Identity = "identity-profile";
    public const string Product = "product-feedback";
    public const string Ai = "ai-advisor";
    public const string Notification = "notification";
    public const string Matching = "matching-network";

    /// <summary>Cluster id and the environment variable holding its base URL.</summary>
    public static readonly IReadOnlyList<(string Cluster, string EnvName)> UpstreamVariables =
    [
        (Identity, GatewayOptions.Env.IdentityUrl),
        (Product, GatewayOptions.Env.ProductUrl),
        (Ai, GatewayOptions.Env.AiUrl),
        (Notification, GatewayOptions.Env.NotificationUrl),
        (Matching, GatewayOptions.Env.MatchingUrl),
    ];

    /// <summary>Identity endpoints that work without a token.</summary>
    public static readonly IReadOnlyList<string> PublicIdentityPaths =
    [
        "/api/identity/register",
        "/api/identity/login",
        "/api/identity/refresh",
    ];

    /// <summary>Protected prefixes and the cluster that serves each one.</summary>
    public static readonly IReadOnlyList<(string Prefix, string Cluster)> ProtectedPrefixes =
    [
        ("/api/identity", Identity),
        ("/api/products", Product),
        ("/api/lookups", Product),
        ("/api/calculators", Product),
        ("/api/readiness", Product),
        ("/api/ai", Ai),
        ("/api/notifications", Notification),
        ("/api/matching", Matching),
        ("/api/connections", Matching),
    ];

    /// <summary>Builds the YARP routes.</summary>
    public static IReadOnlyList<RouteConfig> Routes()
    {
        var routes = new List<RouteConfig>();
        foreach (var path in PublicIdentityPaths)
        {
            routes.Add(new RouteConfig
            {
                RouteId = "public" + path.Replace('/', '-'),
                ClusterId = Identity,
                Order = 0,
                Match = new RouteMatch { Path = path },
                AuthorizationPolicy = Auth.Anonymous,
                RateLimiterPolicy = Limits.Auth,
            });
        }

        foreach (var (prefix, cluster) in ProtectedPrefixes)
        {
            routes.Add(new RouteConfig
            {
                RouteId = prefix.TrimStart('/').Replace('/', '-'),
                ClusterId = cluster,
                Order = 10,
                // The catch-all is optional, so the bare prefix (e.g. /api/products) matches too.
                Match = new RouteMatch { Path = prefix + "/{**rest}" },
                AuthorizationPolicy = Auth.Authenticated,
                RateLimiterPolicy = Limits.Api,
            });
        }

        return routes;
    }

    /// <summary>Builds one cluster per upstream service.</summary>
    public static IReadOnlyList<ClusterConfig> Clusters(GatewayOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Upstreams
            .Select(u => new ClusterConfig
            {
                ClusterId = u.Key,
                Destinations = new Dictionary<string, DestinationConfig>
                {
                    [u.Key] = new() { Address = u.Value.ToString() },
                },
            })
            .ToList();
    }
}
