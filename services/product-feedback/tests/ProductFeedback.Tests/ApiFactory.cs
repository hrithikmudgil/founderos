using System.Net.Http.Headers;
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
using Microsoft.Extensions.Hosting;
using ProductFeedback.Data;

namespace ProductFeedback.Tests;

/// <summary>
/// Runs the real service in memory with SQLite instead of PostgreSQL. Background services (the outbox publisher)
/// are removed, so staged events stay in <c>outbox_messages</c> where the tests can read them. Tokens are minted
/// with the shared <see cref="JwtTokenIssuer"/> and the same settings, as identity-profile would issue them.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-only-signing-key-0123456789abcdef0123";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public ApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting(EnvNames.JwtIssuer, "founderos");
        builder.UseSetting(EnvNames.JwtAudience, "founderos-web");
        builder.UseSetting(EnvNames.JwtSigningKey, SigningKey);
        builder.UseSetting(EnvNames.DbConnection, "Host=unused");
        builder.UseSetting(EnvNames.RabbitMqUrl, "amqp://guest:guest@unused:5672/");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.RemoveAll<DbContextOptions<ProductDb>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ProductDb>>();
            services.AddDbContext<ProductDb>(o => o.UseSqlite(_connection));
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ProductDb>().Database.EnsureCreated();
        return host;
    }

    public ProductDb Db() => Services.CreateScope().ServiceProvider.GetRequiredService<ProductDb>();

    /// <summary>A client authenticated as a new user with its own tenant.</summary>
    public TestUser User(string role = Roles.Founder, Guid? tenantId = null)
    {
        var user = new TestUser(Guid.NewGuid(), tenantId ?? Guid.NewGuid(), role);
        var issuer = new JwtTokenIssuer(Services.GetRequiredService<FounderosSettings>());
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.CreateAccessToken(user.UserId.ToString(), role, user.TenantId.ToString()));
        user.Client = client;
        return user;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

public sealed record TestUser(Guid UserId, Guid TenantId, string Role)
{
    public HttpClient Client { get; set; } = null!;
}
