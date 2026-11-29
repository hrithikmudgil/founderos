using System.Text.Json;
using AiAdvisor.Domain;
using Founderos.Common.Observability;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace AiAdvisor.Caching;

/// <summary>A cached analysis and the provider that produced it.</summary>
public sealed record CachedAnalysis(string Provider, AnalysisResult Result);

/// <summary>
/// Result cache keyed by the hash of the normalised input (ADR-0004), so a repeated submission uses no provider call.
/// A cache failure is never fatal: reads count as a miss and writes are dropped, both logged and counted.
/// </summary>
public interface IResultCache
{
    Task<CachedAnalysis?> GetAsync(string key, CancellationToken ct);

    Task SetAsync(string key, CachedAnalysis value, CancellationToken ct);
}

/// <summary>Cache keys: <c>ai:analysis:v1:{providers}:{sha256}</c>. The provider chain is part of the key so that
/// changing <c>AI_PROVIDER_CHAIN</c> between experiment runs never serves another chain's results.</summary>
public static class CacheKeys
{
    public static string Analysis(IReadOnlyList<string> providers, string inputHash) =>
        $"ai:analysis:v1:{string.Join(',', providers)}:{inputHash}";
}

/// <summary>Redis implementation (<c>REDIS_URL</c>). Entries expire after <see cref="Ttl"/>.</summary>
public sealed class RedisResultCache(IConnectionMultiplexer redis, ILogger<RedisResultCache> logger) : IResultCache
{
    public static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    public async Task<CachedAnalysis?> GetAsync(string key, CancellationToken ct)
    {
        try
        {
            var value = await redis.GetDatabase().StringGetAsync(key);
            if (value.IsNullOrEmpty)
            {
                AiMetrics.Cache.WithLabels("miss").Inc();
                return null;
            }
            AiMetrics.Cache.WithLabels("hit").Inc();
            return JsonSerializer.Deserialize<CachedAnalysis>(value.ToString(), JsonSerializerOptions.Web);
        }
        catch (Exception ex) when (ex is RedisException or JsonException or TimeoutException)
        {
            AiMetrics.Cache.WithLabels("error").Inc();
            logger.LogWarning(ex, "Result cache read failed; treated as a miss");
            return null;
        }
    }

    public async Task SetAsync(string key, CachedAnalysis value, CancellationToken ct)
    {
        try
        {
            await redis.GetDatabase().StringSetAsync(key, JsonSerializer.Serialize(value, JsonSerializerOptions.Web), Ttl);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            AiMetrics.Cache.WithLabels("error").Inc();
            logger.LogWarning(ex, "Result cache write failed; result not cached");
        }
    }
}

/// <summary>Used when the pipeline mode has no cache (<c>sync</c>, <c>async</c>): always a miss, counts nothing.</summary>
public sealed class NoResultCache : IResultCache
{
    public Task<CachedAnalysis?> GetAsync(string key, CancellationToken ct) => Task.FromResult<CachedAnalysis?>(null);

    public Task SetAsync(string key, CachedAnalysis value, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Turns <c>REDIS_URL</c> into StackExchange.Redis options.</summary>
public static class RedisUrl
{
    /// <summary>
    /// Accepts <c>redis://[user:password@]host[:port][/db]</c> (the form used in <c>.env.example</c>) or a plain
    /// StackExchange.Redis configuration string such as <c>localhost:6379</c>. The connection is lazy and retries in
    /// the background, so the service starts even while Redis is down.
    /// </summary>
    public static ConfigurationOptions Parse(string url)
    {
        ConfigurationOptions options;
        if (url.StartsWith("redis://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(url);
            options = new ConfigurationOptions();
            options.EndPoints.Add(uri.Host, uri.IsDefaultPort || uri.Port < 0 ? 6379 : uri.Port);
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                var parts = Uri.UnescapeDataString(uri.UserInfo).Split(':', 2);
                if (parts.Length == 2)
                {
                    if (parts[0].Length > 0) options.User = parts[0];
                    options.Password = parts[1];
                }
                else
                {
                    options.Password = parts[0];
                }
            }
            var db = uri.AbsolutePath.Trim('/');
            if (db.Length > 0)
            {
                options.DefaultDatabase = int.TryParse(db, out var n) && n >= 0
                    ? n
                    : throw new InvalidOperationException("REDIS_URL has an invalid database number.");
            }
        }
        else
        {
            options = ConfigurationOptions.Parse(url);
        }
        options.AbortOnConnectFail = false;
        options.ConnectTimeout = 3000;
        options.SyncTimeout = 1000;
        options.AsyncTimeout = 1000;
        return options;
    }
}

/// <summary>Readiness check <c>redis</c> (only registered when the pipeline mode uses the cache).</summary>
internal sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await redis.GetDatabase().PingAsync().WaitAsync(HealthTags.CheckTimeout, cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis is unreachable.", ex);
        }
    }
}
