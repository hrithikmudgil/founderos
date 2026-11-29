using Microsoft.EntityFrameworkCore;

namespace Founderos.Common.Outbox;

/// <summary>
/// Adds the outbox and inbox tables to a service's EF Core model. Call from <c>OnModelCreating</c>,
/// then create a migration as usual; the tables live in the service's own database.
/// </summary>
public static class MessagingModelBuilderExtensions
{
    /// <summary>Maps <see cref="OutboxMessage"/> to <c>outbox_messages</c> (needed by producers).</summary>
    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.Type).HasColumnName("type").HasMaxLength(200).IsRequired();
            e.Property(x => x.Payload).HasColumnName("payload").IsRequired();
            e.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(128).IsRequired();
            e.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            e.Property(x => x.PublishedAt).HasColumnName("published_at");
            e.Property(x => x.Attempts).HasColumnName("attempts");
            e.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(2000);
            e.HasIndex(x => new { x.PublishedAt, x.OccurredAt }).HasDatabaseName("ix_outbox_messages_pending");
        });
        return modelBuilder;
    }

    /// <summary>Maps <see cref="ProcessedEvent"/> to <c>processed_events</c> (needed by consumers).</summary>
    public static ModelBuilder AddInbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<ProcessedEvent>(e =>
        {
            e.ToTable("processed_events");
            e.HasKey(x => x.EventId);
            e.Property(x => x.EventId).HasColumnName("event_id").ValueGeneratedNever();
            e.Property(x => x.Type).HasColumnName("type").HasMaxLength(200).IsRequired();
            e.Property(x => x.ProcessedAt).HasColumnName("processed_at");
        });
        return modelBuilder;
    }
}
