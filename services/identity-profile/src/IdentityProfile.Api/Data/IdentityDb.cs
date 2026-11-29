using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;

namespace IdentityProfile.Data;

/// <summary>The identity_db database (role svc_identity). Tables use snake_case names.</summary>
public sealed class IdentityDb(DbContextOptions<IdentityDb> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Profile> Profiles => Set<Profile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddOutbox();

        modelBuilder.Entity<Tenant>(e =>
        {
            e.ToTable("tenants");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
            e.Property(x => x.NormalizedEmail).HasColumnName("normalized_email").HasMaxLength(254).IsRequired();
            e.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(500).IsRequired();
            e.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(100).IsRequired();
            e.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => x.NormalizedEmail).IsUnique().HasDatabaseName("ux_users_normalized_email");
            e.HasIndex(x => x.TenantId).HasDatabaseName("ix_users_tenant_id");
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            e.Property(x => x.RevokedAt).HasColumnName("revoked_at");
            e.Property(x => x.ReplacedById).HasColumnName("replaced_by_id");
            e.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_refresh_tokens_token_hash");
            e.HasIndex(x => x.UserId).HasDatabaseName("ix_refresh_tokens_user_id");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Profile>(e =>
        {
            e.ToTable("profiles");
            e.HasKey(x => x.UserId);
            e.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
            e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).IsRequired();
            e.Property(x => x.City).HasColumnName("city").HasMaxLength(80);
            e.Property(x => x.Bio).HasColumnName("bio").HasMaxLength(2000);
            e.Property(x => x.StartupName).HasColumnName("startup_name").HasMaxLength(120);
            e.Property(x => x.Sector).HasColumnName("sector").HasMaxLength(60);
            e.Property(x => x.Stage).HasColumnName("stage").HasMaxLength(20);
            e.Property(x => x.TeamSize).HasColumnName("team_size");
            e.Property(x => x.Offers).HasColumnName("offers");
            e.Property(x => x.Asks).HasColumnName("asks");
            e.Property(x => x.Sectors).HasColumnName("sectors");
            e.Property(x => x.Stages).HasColumnName("stages");
            e.Property(x => x.TicketMin).HasColumnName("ticket_min");
            e.Property(x => x.TicketMax).HasColumnName("ticket_max");
            e.Property(x => x.Geographies).HasColumnName("geographies");
            e.Property(x => x.Completeness).HasColumnName("completeness");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            e.HasIndex(x => x.TenantId).HasDatabaseName("ix_profiles_tenant_id");
            e.HasOne<User>().WithOne().HasForeignKey<Profile>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
