using System.Net.Http.Headers;
using System.Net.Http.Json;
using Founderos.Common.Configuration;
using IdentityProfile.Data;
using IdentityProfile.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace IdentityProfile.Tests;

/// <summary>
/// Runs the real service in memory with SQLite instead of PostgreSQL. Background services (the outbox publisher)
/// are removed, so staged events stay in <c>outbox_messages</c> where the tests can read them.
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
            services.RemoveAll<DbContextOptions<IdentityDb>>();
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDb>>();
            services.AddDbContext<IdentityDb>(o => o.UseSqlite(_connection));
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IdentityDb>().Database.EnsureCreated();
        return host;
    }

    public IdentityDb Db() => Services.CreateScope().ServiceProvider.GetRequiredService<IdentityDb>();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

internal static class ClientExtensions
{
    public static async Task<AuthResponse> RegisterAsync(
        this HttpClient client, string email, string role = "Founder", string password = "correct-horse-1", string displayName = "Asha Verma")
    {
        var response = await client.PostAsJsonAsync("/api/identity/register", new { email, password, displayName, role });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    public static HttpClient WithToken(this HttpClient client, string accessToken)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }
}
