using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Notifications.Data;

/// <summary>The notification_db database (role svc_notification). Tables use snake_case names.</summary>
public sealed class NotificationDb(DbContextOptions<NotificationDb> options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Consumer side only: processed_events de-duplicates incoming events. The service publishes nothing yet.
        modelBuilder.AddInbox();

        modelBuilder.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(64).IsRequired();
            e.Property(x => x.UserId).HasColumnName("user_id").HasMaxLength(64).IsRequired();
            e.Property(x => x.Type).HasColumnName("type").HasMaxLength(60).IsRequired();
            e.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            e.Property(x => x.Body).HasColumnName("body").HasMaxLength(2000).IsRequired();
            e.Property(x => x.SourceEventId).HasColumnName("source_event_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.ReadAt).HasColumnName("read_at");
            e.HasIndex(x => new { x.TenantId, x.UserId, x.CreatedAt }).HasDatabaseName("ix_notifications_recipient_created_at");
            e.HasIndex(x => new { x.SourceEventId, x.UserId }).IsUnique().HasDatabaseName("ux_notifications_source_event_user");
        });

        modelBuilder.Entity<EmailMessage>(e =>
        {
            e.ToTable("email_messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.NotificationId).HasColumnName("notification_id");
            e.Property(x => x.TenantId).HasColumnName("tenant_id").HasMaxLength(64).IsRequired();
            e.Property(x => x.ToAddress).HasColumnName("to_address").HasMaxLength(320).IsRequired();
            e.Property(x => x.ToName).HasColumnName("to_name").HasMaxLength(100);
            e.Property(x => x.Subject).HasColumnName("subject").HasMaxLength(200).IsRequired();
            e.Property(x => x.TextBody).HasColumnName("text_body").IsRequired();
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            e.Property(x => x.Attempts).HasColumnName("attempts");
            e.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");
            e.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(2000);
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.SentAt).HasColumnName("sent_at");
            e.HasIndex(x => new { x.Status, x.NextAttemptAt }).HasDatabaseName("ix_email_messages_due");
        });

        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            // Tests only: SQLite cannot compare or ORDER BY a DateTimeOffset, so store UTC ticks there.
            // PostgreSQL (and the committed migrations) keep timestamptz.
            var utcTicks = new ValueConverter<DateTimeOffset, long>(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(t => t.GetProperties())
                         .Where(p => p.ClrType == typeof(DateTimeOffset) || p.ClrType == typeof(DateTimeOffset?)))
            {
                property.SetValueConverter(utcTicks);
            }
        }
    }
}
