using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AiAdvisor.Data;

/// <summary>The ai_db database (role svc_ai). Tables use snake_case names.</summary>
public sealed class AiDb(DbContextOptions<AiDb> options) : DbContext(options)
{
    public DbSet<AnalysisJob> AnalysisJobs => Set<AnalysisJob>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // No events yet: B-05 adds the outbox for ai.analysis-completed.v1 (modelBuilder.AddOutbox()) and a migration.

        modelBuilder.Entity<AnalysisJob>(e =>
        {
            e.ToTable("analysis_jobs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.ProductId).HasColumnName("product_id");
            e.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
            e.Property(x => x.InputJson).HasColumnName("input_json").IsRequired();
            e.Property(x => x.InputHash).HasColumnName("input_hash").HasMaxLength(64).IsRequired();
            e.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(40);
            e.Property(x => x.Cached).HasColumnName("cached");
            e.Property(x => x.ResultJson).HasColumnName("result_json");
            e.Property(x => x.Error).HasColumnName("error").HasMaxLength(2000);
            e.Property(x => x.Attempts).HasColumnName("attempts");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.StartedAt).HasColumnName("started_at");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
            e.HasIndex(x => new { x.Status, x.CreatedAt }).HasDatabaseName("ix_analysis_jobs_status_created_at");
            e.HasIndex(x => new { x.TenantId, x.CreatedAt }).HasDatabaseName("ix_analysis_jobs_tenant_created_at");
        });

        modelBuilder.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("idempotency_keys");
            e.HasKey(x => new { x.TenantId, x.Scope, x.Key });
            e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.Scope).HasColumnName("scope").HasMaxLength(100);
            e.Property(x => x.Key).HasColumnName("key").HasMaxLength(200);
            e.Property(x => x.RequestHash).HasColumnName("request_hash").HasMaxLength(64).IsRequired();
            e.Property(x => x.ResourceId).HasColumnName("resource_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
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
