using Founderos.Common.Configuration;
using Founderos.Common.Messaging;
using Founderos.Common.Outbox;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Configuration;

namespace Founderos.Common.Tests;

internal static class TestSettings
{
    public const string SigningKey = "test-only-signing-key-0123456789abcdef0123";

    public static Dictionary<string, string?> Values(string key = SigningKey) => new()
    {
        [EnvNames.JwtIssuer] = "founderos",
        [EnvNames.JwtAudience] = "founderos-web",
        [EnvNames.JwtSigningKey] = key,
    };

    public static IConfiguration Configuration(IDictionary<string, string?>? values = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(values ?? Values()).Build();

    public static FounderosSettings Settings(string key = SigningKey) =>
        FounderosSettings.Load(Configuration(Values(key)), "test-service");
}

/// <summary>A tiny service database: one business table plus the outbox and inbox.</summary>
internal sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
{
    public DbSet<Note> Notes => Set<Note>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Note>().HasKey(n => n.Id);
        modelBuilder.AddOutbox().AddInbox();
    }

    // SQLite cannot order by DateTimeOffset; PostgreSQL can. Tests store them as sortable ticks.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
}

internal sealed class Note
{
    public int Id { get; set; }
    public string Text { get; set; } = string.Empty;
}

/// <summary>Keeps one in-memory SQLite connection open for the lifetime of a test.</summary>
internal sealed class SqliteDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public SqliteDb()
    {
        _connection.Open();
        using var db = Create();
        db.Database.EnsureCreated();
    }

    public DbContextOptions<TestDbContext> Options => new DbContextOptionsBuilder<TestDbContext>().UseSqlite(_connection).Options;

    public TestDbContext Create() => new(Options);

    public void Dispose() => _connection.Dispose();
}

internal sealed class FakePublisher : IEventPublisher
{
    public List<OutgoingEvent> Sent { get; } = [];
    public int FailAfter { get; set; } = int.MaxValue;

    public Task PublishAsync(OutgoingEvent message, CancellationToken cancellationToken)
    {
        if (Sent.Count >= FailAfter) throw new InvalidOperationException("broker down");
        Sent.Add(message);
        return Task.CompletedTask;
    }
}

internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}
