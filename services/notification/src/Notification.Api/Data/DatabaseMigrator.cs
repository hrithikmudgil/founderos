using Microsoft.EntityFrameworkCore;

namespace Notifications.Data;

/// <summary>
/// Applies the committed EF Core migrations at start-up (PostgreSQL only; tests use SQLite and create the schema
/// themselves). Retries for about a minute so the service can start before the database is ready.
/// </summary>
internal static class DatabaseMigrator
{
    private const int Attempts = 20;
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(3);

    public static async Task MigrateAsync(IServiceProvider services, ILogger logger, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<NotificationDb>();
            if (!db.Database.IsNpgsql()) return;
            try
            {
                await db.Database.MigrateAsync(ct);
                logger.LogInformation("Database migrations applied");
                return;
            }
            catch (Exception ex) when (attempt < Attempts && !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Migration attempt {Attempt} failed; retrying in {Delay}", attempt, Delay);
                await Task.Delay(Delay, ct);
            }
        }
    }
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without the service's environment variables.</summary>
internal sealed class DesignTimeNotificationDbFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<NotificationDb>
{
    public NotificationDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<NotificationDb>()
        .UseNpgsql("Host=localhost;Database=notification_db;Username=svc_notification")
        .Options);
}
