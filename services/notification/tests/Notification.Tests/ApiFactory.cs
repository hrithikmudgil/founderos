using System.Net.Http.Headers;
using Founderos.Common.Auth;
using Founderos.Common.Configuration;
using Founderos.Common.Events;
using Founderos.Common.Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Notifications.Data;
using Notifications.Email;
using Notifications.Handlers;

namespace Notifications.Tests;

/// <summary>
/// Runs the real service in memory with SQLite instead of PostgreSQL. Background services (the RabbitMQ consumer and
/// the e-mail sender) are removed; tests call the event handler and the <see cref="EmailDispatcher"/> directly.
/// SMTP is replaced by <see cref="FakeEmailTransport"/> and the clock by <see cref="FakeTime"/>.
/// </summary>
public sealed class ApiFactory(bool emailEnabled = true) : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-only-signing-key-0123456789abcdef0123";

    private readonly SqliteConnection _connection = OpenConnection();

    public FakeEmailTransport Transport { get; } = new();

    public FakeTime Time { get; } = new(new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero));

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
        builder.UseSetting(EnvNames.RabbitMqUrl, "amqp://guest:guest@unused:5672/");
        builder.UseSetting(EnvNames.SmtpHost, emailEnabled ? "smtp.unused" : "");
        builder.UseSetting(EnvNames.SmtpPort, "1025");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.RemoveAll<DbContextOptions<NotificationDb>>();
            services.RemoveAll<IDbContextOptionsConfiguration<NotificationDb>>();
            services.AddDbContext<NotificationDb>(o => o.UseSqlite(_connection));
            services.RemoveAll<IEmailTransport>();
            services.AddSingleton<IEmailTransport>(Transport);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<NotificationDb>().Database.EnsureCreated();
        return host;
    }

    public NotificationDb Db() => Services.CreateScope().ServiceProvider.GetRequiredService<NotificationDb>();

    /// <summary>
    /// Runs the handler the way the shared consumer does: in one scope, then <c>SaveChanges</c>
    /// (the consumer adds the processed_events row in the same transaction; that part is tested in Founderos.Common).
    /// </summary>
    public async Task HandleAsync(EventEnvelope envelope)
    {
        await using var scope = Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UserRegisteredHandler>();
        await ((IEventHandler)handler).HandleAsync(envelope, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<NotificationDb>().SaveChangesAsync();
    }

    public async Task<EmailPassResult> SendEmailsAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EmailDispatcher>().SendDueAsync(CancellationToken.None);
    }

    /// <summary>A client authenticated as <paramref name="userId"/> in <paramref name="tenantId"/>.</summary>
    public HttpClient Client(string userId, string tenantId, string role = Roles.Founder)
    {
        var issuer = new JwtTokenIssuer(Services.GetRequiredService<FounderosSettings>());
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.CreateAccessToken(userId, role, tenantId));
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

public sealed class FakeTime(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

public sealed class FakeEmailTransport : IEmailTransport
{
    private readonly Lock _lock = new();

    public List<EmailMessage> Sent { get; } = [];

    /// <summary>Number of upcoming sends that throw.</summary>
    public int FailNext { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        lock (_lock)
        {
            if (FailNext > 0)
            {
                FailNext--;
                throw new System.Net.Mail.SmtpException("smtp down");
            }
            Sent.Add(message);
        }
        return Task.CompletedTask;
    }
}

internal static class Events
{
    public static EventEnvelope UserRegistered(
        string userId, string? tenantId, string email = "asha@example.com", string displayName = "Asha Verma", string role = "Founder") =>
        EventEnvelope.Create(
            "identity.user-registered.v1", "identity-profile", "corr-1", tenantId,
            new { userId, email, displayName, role }, DateTimeOffset.UtcNow);
}
