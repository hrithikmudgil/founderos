using System.Text.Json;
using Founderos.Common.Correlation;
using Founderos.Common.Events;
using Founderos.Common.Messaging;
using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Founderos.Common.Tests;

public sealed class OutboxTests : IDisposable
{
    private readonly SqliteDb _sqlite = new();
    private readonly FixedTime _time = new(new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero));

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Event_commits_with_the_state_change()
    {
        await using (var db = _sqlite.Create())
        {
            var outbox = new EfEventOutbox<TestDbContext>(db, new ServiceIdentity("identity-profile"), _time);
            db.Notes.Add(new Note { Text = "hello" });
            CorrelationId.Current = "req-7";
            EventEnvelope envelope;
            try
            {
                envelope = outbox.Enqueue("identity.user-registered.v1", new { userId = "u-1" }, "t-1");
            }
            finally
            {
                CorrelationId.Current = null;
            }
            await db.SaveChangesAsync();
            Assert.Equal("req-7", envelope.CorrelationId);
        }

        await using var check = _sqlite.Create();
        Assert.Equal(1, await check.Notes.CountAsync());
        var row = await check.Set<OutboxMessage>().SingleAsync();
        Assert.Null(row.PublishedAt);
        Assert.Equal("identity.user-registered.v1", row.Type);
        var payload = EventEnvelope.Parse(System.Text.Encoding.UTF8.GetBytes(row.Payload));
        Assert.Equal(row.Id, payload.Id);
        Assert.Equal("identity-profile", payload.Producer);
        Assert.Equal("t-1", payload.TenantId);
        Assert.Equal("req-7", row.CorrelationId);
    }

    [Fact]
    public async Task Event_is_discarded_when_the_unit_of_work_is_not_saved()
    {
        await using (var db = _sqlite.Create())
        {
            var outbox = new EfEventOutbox<TestDbContext>(db, new ServiceIdentity("svc"), _time);
            outbox.Enqueue("a.b.v1", new { x = 1 }, null);
            // no SaveChanges: simulates a failed request
        }
        await using var check = _sqlite.Create();
        Assert.Equal(0, await check.Set<OutboxMessage>().CountAsync());
    }

    [Fact]
    public async Task Processor_publishes_in_order_and_marks_rows()
    {
        await SeedAsync(3);
        var publisher = new FakePublisher();
        var result = await Processor(publisher).PublishPendingAsync(CancellationToken.None);

        Assert.Equal(new OutboxBatchResult(3, 0), result);
        Assert.Equal(["e0.x.v1", "e1.x.v1", "e2.x.v1"], publisher.Sent.Select(s => s.Type));
        await using var check = _sqlite.Create();
        Assert.All(await check.Set<OutboxMessage>().ToListAsync(), m => Assert.Equal(_time.Now, m.PublishedAt));

        // A second pass has nothing to do.
        Assert.Equal(new OutboxBatchResult(0, 0), await Processor(publisher).PublishPendingAsync(CancellationToken.None));
        Assert.Equal(3, publisher.Sent.Count);
    }

    [Fact]
    public async Task Processor_stops_at_the_first_failure_and_keeps_the_rest_pending()
    {
        await SeedAsync(3);
        var publisher = new FakePublisher { FailAfter = 1 };
        var result = await Processor(publisher).PublishPendingAsync(CancellationToken.None);

        Assert.Equal(new OutboxBatchResult(1, 1), result);
        await using (var check = _sqlite.Create())
        {
            var rows = await check.Set<OutboxMessage>().OrderBy(m => m.OccurredAt).ToListAsync();
            Assert.NotNull(rows[0].PublishedAt);
            Assert.Null(rows[1].PublishedAt);
            Assert.Equal(1, rows[1].Attempts);
            Assert.Equal("broker down", rows[1].LastError);
            Assert.Null(rows[2].PublishedAt);
            Assert.Equal(0, rows[2].Attempts);
        }

        // Broker back: the remaining two go out, in order.
        publisher.FailAfter = int.MaxValue;
        Assert.Equal(new OutboxBatchResult(2, 0), await Processor(publisher).PublishPendingAsync(CancellationToken.None));
        Assert.Equal(["e0.x.v1", "e1.x.v1", "e2.x.v1"], publisher.Sent.Select(s => s.Type));
    }

    [Fact]
    public async Task Processor_respects_the_batch_size()
    {
        await SeedAsync(5);
        var publisher = new FakePublisher();
        var result = await Processor(publisher, batchSize: 2).PublishPendingAsync(CancellationToken.None);
        Assert.Equal(2, result.Published);
    }

    private async Task SeedAsync(int count)
    {
        await using var db = _sqlite.Create();
        for (var i = count - 1; i >= 0; i--) // inserted in reverse to prove ordering by occurred_at
        {
            var e = EventEnvelope.Create($"e{i}.x.v1", "svc", "c", null, new { i }, _time.Now.AddSeconds(i));
            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = e.Id, Type = e.Type, Payload = e.ToJson(), CorrelationId = e.CorrelationId, OccurredAt = e.OccurredAt,
            });
        }
        await db.SaveChangesAsync();
    }

    private OutboxProcessor<TestDbContext> Processor(IEventPublisher publisher, int batchSize = 50)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _sqlite.Create());
        var sp = services.BuildServiceProvider();
        return new OutboxProcessor<TestDbContext>(
            sp.GetRequiredService<IServiceScopeFactory>(), publisher,
            Options.Create(new MessagingOptions { OutboxBatchSize = batchSize }), _time,
            NullLogger<OutboxProcessor<TestDbContext>>.Instance);
    }
}
