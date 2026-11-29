using System.Collections.Concurrent;
using System.Net.Http.Headers;
using AiAdvisor.Caching;
using AiAdvisor.Data;
using AiAdvisor.Jobs;
using Founderos.Common.Auth;
using Founderos.Common.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace AiAdvisor.Tests;

/// <summary>
/// Runs the real service in memory with SQLite instead of PostgreSQL and <see cref="MemoryResultCache"/> instead of
/// Redis. The background worker is not started; tests call <see cref="RunWorkerAsync"/> to run one pass.
/// </summary>
public sealed class ApiFactory(string mode = "full", string chain = "rules", double mockErrorRate = 0) : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-only-signing-key-0123456789abcdef0123";

    private readonly SqliteConnection _connection = OpenConnection();

    public MemoryResultCache Cache { get; } = new();

    private static SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        return connection;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting(EnvNames.JwtIssuer, "founderos");
        builder.UseSetting(EnvNames.JwtAudience, "founderos-web");
        builder.UseSetting(EnvNames.JwtSigningKey, SigningKey);
        builder.UseSetting(EnvNames.DbConnection, "Host=unused");
        builder.UseSetting(EnvNames.RedisUrl, "redis://unused:6379");
        builder.UseSetting(AiEnvNames.PipelineMode, mode);
        builder.UseSetting(AiEnvNames.ProviderChain, chain);
        builder.UseSetting(AiEnvNames.MockErrorRate, mockErrorRate.ToString(System.Globalization.CultureInfo.InvariantCulture));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.RemoveAll<DbContextOptions<AiDb>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AiDb>>();
            services.AddDbContext<AiDb>(o => o.UseSqlite(_connection));
            services.RemoveAll<IConnectionMultiplexer>();
            if (mode is "async-cache" or "full")
            {
                services.RemoveAll<IResultCache>();
                services.AddSingleton<IResultCache>(Cache);
            }
            // No Redis in unit tests: drop the redis readiness check.
            services.Configure<HealthCheckServiceOptions>(o =>
            {
                foreach (var r in o.Registrations.Where(r => r.Name == "redis").ToList()) o.Registrations.Remove(r);
            });
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AiDb>().Database.EnsureCreated();
        return host;
    }

    public AiDb Db() => Services.CreateScope().ServiceProvider.GetRequiredService<AiDb>();

    public Task<int> RunWorkerAsync() => Services.GetRequiredService<AnalysisWorker>().ProcessPendingAsync(CancellationToken.None);

    /// <summary>A client authenticated as <paramref name="userId"/> in <paramref name="tenantId"/>.</summary>
    public HttpClient Client(Guid userId, Guid tenantId, string role = Roles.Founder)
    {
        var issuer = new JwtTokenIssuer(Services.GetRequiredService<FounderosSettings>());
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.CreateAccessToken(userId.ToString(), role, tenantId.ToString()));
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

/// <summary>In-memory stand-in for Redis that counts reads and writes.</summary>
public sealed class MemoryResultCache : IResultCache
{
    public ConcurrentDictionary<string, CachedAnalysis> Entries { get; } = new();

    public int Hits;
    public int Misses;

    public Task<CachedAnalysis?> GetAsync(string key, CancellationToken ct)
    {
        if (Entries.TryGetValue(key, out var value))
        {
            Interlocked.Increment(ref Hits);
            return Task.FromResult<CachedAnalysis?>(value);
        }
        Interlocked.Increment(ref Misses);
        return Task.FromResult<CachedAnalysis?>(null);
    }

    public Task SetAsync(string key, CachedAnalysis value, CancellationToken ct)
    {
        Entries[key] = value;
        return Task.CompletedTask;
    }
}
