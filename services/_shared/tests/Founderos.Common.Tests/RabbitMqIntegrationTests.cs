using System.Text;
using Founderos.Common.Configuration;
using Founderos.Common.Events;
using Founderos.Common.Messaging;
using Founderos.Common.Observability;
using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

namespace Founderos.Common.Tests;

/// <summary>Runs only when FOUNDEROS_TEST_RABBITMQ_URL is set (for example amqp://founderos:founderos_dev@localhost:5672/).</summary>
public sealed class RabbitMqFactAttribute : FactAttribute
{
    public const string Variable = "FOUNDEROS_TEST_RABBITMQ_URL";

    public RabbitMqFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = $"Set {Variable} to run broker tests.";
        }
    }
}

public sealed class RabbitMqIntegrationTests : IAsyncLifetime
{
    private const string EventType = "test.note-requested.v1";
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"founderos-it-{Guid.NewGuid():N}.db");
    private readonly string _queue = $"it-{Guid.NewGuid():N}";
    private IHost _host = null!;
    private IConnection? _testConnection;

    private sealed record NoteRequested(string Text);

    private sealed class NoteHandler(TestDbContext db) : TypedEventHandler<NoteRequested>
    {
        protected override Task HandleAsync(EventEnvelope envelope, NoteRequested data, CancellationToken cancellationToken)
        {
            db.Notes.Add(new Note { Text = data.Text });
            return Task.CompletedTask;
        }
    }

    private sealed class AlwaysFails : IEventHandler
    {
        public Task HandleAsync(EventEnvelope envelope, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("handler bug");
    }

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(RabbitMqFactAttribute.Variable))) return;

        var values = TestSettings.Values();
        values[EnvNames.RabbitMqUrl] = Environment.GetEnvironmentVariable(RabbitMqFactAttribute.Variable);
        var settings = FounderosSettings.Load(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), "it-service");

        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddDbContext<TestDbContext>(o => o.UseSqlite($"Data Source={_dbPath}"));
        builder.Services
            .AddFounderosMessaging(settings, o => o.OutboxPollInterval = TimeSpan.FromMilliseconds(100))
            .AddOutbox<TestDbContext>()
            .AddConsumer<TestDbContext>(_queue, c => c
                .On<NoteHandler>(EventType)
                .On<AlwaysFails>("test.always-fails.v1"));
        _host = builder.Build();

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TestDbContext>().Database.EnsureCreatedAsync();
        }
        await _host.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_host is null) return;
        await _host.StopAsync();
        _host.Dispose();
        await using (var channel = await OpenChannelAsync())
        {
            await channel.QueueDeleteAsync(_queue);
            await channel.QueueDeleteAsync(_queue + ".dlq");
        }
        await _testConnection!.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [RabbitMqFact]
    public async Task Outbox_event_reaches_the_consumer_once_even_when_redelivered()
    {
        var health = await _host.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(c => c.Tags.Contains(HealthTags.Ready));
        Assert.Equal(HealthStatus.Healthy, health.Status);

        await WaitForQueueAsync();

        EventEnvelope sent;
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            sent = scope.ServiceProvider.GetRequiredService<IEventOutbox>().Enqueue(EventType, new NoteRequested("hi"), "t-1");
            await db.SaveChangesAsync();
        }

        await WaitUntilAsync(async db => await db.Notes.CountAsync() == 1);
        await WaitUntilAsync(async db => await db.Set<OutboxMessage>().AllAsync(m => m.PublishedAt != null));

        // Simulate at-least-once delivery: the same envelope arrives again.
        await using (var channel = await OpenChannelAsync())
        {
            await channel.BasicPublishAsync("founderos.events", EventType, Encoding.UTF8.GetBytes(sent.ToJson()));
        }
        var duplicateLine = $"founderos_events_consumed_total{{type=\"{EventType}\",result=\"duplicate\"}}";
        for (var i = 0; i < 100 && !ConfigurationTests.ScrapeMetrics().Contains(duplicateLine); i++)
        {
            await Task.Delay(100);
        }
        Assert.Contains(duplicateLine, ConfigurationTests.ScrapeMetrics());

        await using var check = NewDb();
        Assert.Equal("hi", (await check.Notes.SingleAsync()).Text);
        Assert.Equal(sent.Id, (await check.Set<ProcessedEvent>().SingleAsync()).EventId);
    }

    [RabbitMqFact]
    public async Task Invalid_and_failing_messages_end_in_the_dead_letter_queue()
    {
        await WaitForQueueAsync();
        await using var channel = await OpenChannelAsync();
        await channel.BasicPublishAsync("founderos.events", EventType, Encoding.UTF8.GetBytes("not an envelope"));
        var failing = EventEnvelope.Create("test.always-fails.v1", "it", "c", null, new { }, DateTimeOffset.UtcNow);
        await channel.BasicPublishAsync("founderos.events", failing.Type, Encoding.UTF8.GetBytes(failing.ToJson()));

        uint inDlq = 0;
        for (var i = 0; i < 50 && inDlq < 2; i++)
        {
            await Task.Delay(200);
            inDlq = (await channel.QueueDeclarePassiveAsync(_queue + ".dlq")).MessageCount;
        }
        Assert.Equal(2u, inDlq);
    }

    private TestDbContext NewDb() =>
        new(new DbContextOptionsBuilder<TestDbContext>().UseSqlite($"Data Source={_dbPath}").Options);

    private async Task WaitUntilAsync(Func<TestDbContext, Task<bool>> condition)
    {
        for (var i = 0; i < 100; i++)
        {
            await using var db = NewDb();
            if (await condition(db)) return;
            await Task.Delay(100);
        }
        Assert.Fail("Condition not met within 10 s.");
    }

    private async Task WaitForQueueAsync()
    {
        for (var i = 0; i < 100; i++)
        {
            // A passive declare of a missing queue closes the channel, so use a fresh one each time.
            await using var channel = await OpenChannelAsync();
            try
            {
                if ((await channel.QueueDeclarePassiveAsync(_queue)).ConsumerCount > 0) return;
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
            {
                // Not declared yet.
            }
            await Task.Delay(100);
        }
        Assert.Fail("Consumer did not start.");
    }

    private async Task<IChannel> OpenChannelAsync()
    {
        if (_testConnection is null)
        {
            var factory = new ConnectionFactory { Uri = new Uri(Environment.GetEnvironmentVariable(RabbitMqFactAttribute.Variable)!) };
            _testConnection = await factory.CreateConnectionAsync();
        }
        return await _testConnection.CreateChannelAsync();
    }
}
