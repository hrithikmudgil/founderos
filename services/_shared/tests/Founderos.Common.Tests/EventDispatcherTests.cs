using Founderos.Common.Events;
using Founderos.Common.Messaging;
using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Founderos.Common.Tests;

public sealed class EventDispatcherTests : IDisposable
{
    private const string Registered = "identity.user-registered.v1";
    private readonly SqliteDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private sealed record UserRegistered(string UserId);

    /// <summary>Writes a note per event, like the notification service writes a welcome notification.</summary>
    private sealed class WelcomeHandler(TestDbContext db) : TypedEventHandler<UserRegistered>
    {
        public static int Calls;

        protected override Task HandleAsync(EventEnvelope envelope, UserRegistered data, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            db.Notes.Add(new Note { Text = "welcome " + data.UserId });
            return Task.CompletedTask;
        }
    }

    private sealed class FailingHandler(TestDbContext db) : IEventHandler
    {
        public Task HandleAsync(EventEnvelope envelope, CancellationToken cancellationToken)
        {
            db.Notes.Add(new Note { Text = "should be rolled back" });
            throw new InvalidOperationException("smtp down");
        }
    }

    private EventDispatcher<TestDbContext> Dispatcher<THandler>() where THandler : class, IEventHandler
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _sqlite.Create());
        var builder = new ConsumerBuilder(services).On<THandler>(Registered);
        var sp = services.BuildServiceProvider();
        return new EventDispatcher<TestDbContext>(
            sp.GetRequiredService<IServiceScopeFactory>(), builder.Handlers, TimeProvider.System, NullLogger.Instance);
    }

    private static EventEnvelope Event(string type = Registered) =>
        EventEnvelope.Create(type, "identity-profile", "c-1", "t-1", new { userId = "u-9" }, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Same_event_twice_is_handled_once()
    {
        var dispatcher = Dispatcher<WelcomeHandler>();
        var envelope = Event();
        var before = WelcomeHandler.Calls;

        Assert.Equal(DispatchResult.Handled, await dispatcher.DispatchAsync(envelope, CancellationToken.None));
        Assert.Equal(DispatchResult.Duplicate, await dispatcher.DispatchAsync(envelope, CancellationToken.None));

        Assert.Equal(before + 1, WelcomeHandler.Calls);
        await using var check = _sqlite.Create();
        Assert.Equal("welcome u-9", (await check.Notes.SingleAsync()).Text);
        Assert.Equal(envelope.Id, (await check.Set<ProcessedEvent>().SingleAsync()).EventId);
    }

    [Fact]
    public async Task Different_events_are_each_handled()
    {
        var dispatcher = Dispatcher<WelcomeHandler>();
        Assert.Equal(DispatchResult.Handled, await dispatcher.DispatchAsync(Event(), CancellationToken.None));
        Assert.Equal(DispatchResult.Handled, await dispatcher.DispatchAsync(Event(), CancellationToken.None));
        await using var check = _sqlite.Create();
        Assert.Equal(2, await check.Notes.CountAsync());
    }

    [Fact]
    public async Task Failed_handler_rolls_back_and_can_be_retried()
    {
        var envelope = Event();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Dispatcher<FailingHandler>().DispatchAsync(envelope, CancellationToken.None));

        await using (var check = _sqlite.Create())
        {
            Assert.Equal(0, await check.Notes.CountAsync());
            Assert.Equal(0, await check.Set<ProcessedEvent>().CountAsync());
        }

        // Redelivery after the fault is fixed is handled normally.
        Assert.Equal(DispatchResult.Handled, await Dispatcher<WelcomeHandler>().DispatchAsync(envelope, CancellationToken.None));
    }

    [Fact]
    public async Task Unregistered_type_is_ignored()
    {
        Assert.Equal(DispatchResult.Ignored,
            await Dispatcher<WelcomeHandler>().DispatchAsync(Event("product.created.v1"), CancellationToken.None));
    }

    [Fact]
    public void Duplicate_or_invalid_registrations_are_rejected()
    {
        var builder = new ConsumerBuilder(new ServiceCollection()).On<WelcomeHandler>(Registered);
        Assert.Throws<InvalidOperationException>(() => builder.On<FailingHandler>(Registered));
        Assert.Throws<ArgumentException>(() => builder.On<FailingHandler>("not-a-type"));
    }
}
