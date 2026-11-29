using System.Text.Json;
using Founderos.Common.Events;
using Microsoft.EntityFrameworkCore;
using Notifications.Data;
using Notifications.Domain;

namespace Notifications.Tests;

/// <summary>From <c>identity.user-registered.v1</c> to a notification row and a delivered e-mail.</summary>
public sealed class EventAndEmailTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static readonly string ContractsDir = Path.Combine(AppContext.BaseDirectory, "contracts");

    [Fact]
    public async Task User_registered_creates_a_welcome_notification_and_queues_an_email()
    {
        var envelope = Events.UserRegistered("u-1", "t-1", email: " Asha@Example.com ");
        await _factory.HandleAsync(envelope);

        using var db = _factory.Db();
        var notification = await db.Notifications.SingleAsync();
        Assert.Equal("t-1", notification.TenantId);
        Assert.Equal("u-1", notification.UserId);
        Assert.Equal(NotificationTypes.Welcome, notification.Type);
        Assert.Equal("Welcome to FounderOS, Asha Verma!", notification.Title);
        Assert.Equal(envelope.Id, notification.SourceEventId);
        Assert.Equal(_factory.Time.GetUtcNow(), notification.CreatedAt);
        Assert.Null(notification.ReadAt);

        var email = await db.EmailMessages.SingleAsync();
        Assert.Equal(notification.Id, email.NotificationId);
        Assert.Equal("Asha@Example.com", email.ToAddress);
        Assert.Equal("Asha Verma", email.ToName);
        Assert.Equal(notification.Title, email.Subject);
        Assert.Equal(EmailStatus.Pending, email.Status);
        Assert.Equal(0, email.Attempts);
    }

    [Fact]
    public async Task Same_event_twice_creates_one_notification_and_one_email()
    {
        var envelope = Events.UserRegistered("u-1", "t-1");
        await _factory.HandleAsync(envelope);
        await _factory.HandleAsync(envelope);

        using var db = _factory.Db();
        Assert.Equal(1, await db.Notifications.CountAsync());
        Assert.Equal(1, await db.EmailMessages.CountAsync());
    }

    [Fact]
    public async Task Invalid_email_still_creates_the_in_app_notification()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1", email: "not an address"));
        using var db = _factory.Db();
        Assert.Equal(1, await db.Notifications.CountAsync());
        Assert.Equal(0, await db.EmailMessages.CountAsync());
    }

    [Fact]
    public async Task Email_off_creates_only_the_in_app_notification()
    {
        using var factory = new ApiFactory(emailEnabled: false);
        await factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));
        using var db = factory.Db();
        Assert.Equal(1, await db.Notifications.CountAsync());
        Assert.Equal(0, await db.EmailMessages.CountAsync());
    }

    [Theory]
    [InlineData("u-1", null)]
    [InlineData("u-1", " ")]
    [InlineData("", "t-1")]
    public async Task Event_without_user_or_tenant_is_rejected(string userId, string? tenantId)
    {
        await Assert.ThrowsAsync<JsonException>(() => _factory.HandleAsync(Events.UserRegistered(userId, tenantId)));
        using var db = _factory.Db();
        Assert.Equal(0, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Committed_contract_example_is_handled()
    {
        var envelope = EventEnvelope.Parse(File.ReadAllBytes(Path.Combine(ContractsDir, "examples", $"{ConsumedEvents.UserRegistered}.json")));
        Assert.Equal(ConsumedEvents.UserRegistered, envelope.Type);

        // The record covers every property of the schema, so nothing in the contract is silently dropped.
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractsDir, "schemas", $"{ConsumedEvents.UserRegistered}.schema.json")));
        var schemaProps = schema.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order();
        var recordProps = typeof(UserRegisteredV1).GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).Order();
        Assert.Equal(schemaProps, recordProps);

        await _factory.HandleAsync(envelope);
        using var db = _factory.Db();
        var notification = await db.Notifications.SingleAsync();
        Assert.Equal(envelope.TenantId, notification.TenantId);
        Assert.Equal("u-2001", notification.UserId);
        Assert.Contains("Asha Verma", notification.Title, StringComparison.Ordinal);
        Assert.Equal("founder@example.com", (await db.EmailMessages.SingleAsync()).ToAddress);
    }

    [Fact]
    public async Task Queued_email_is_sent_once_and_marked_sent()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));

        Assert.Equal(new Email.EmailPassResult(1, 0, 0), await _factory.SendEmailsAsync());
        Assert.Equal(new Email.EmailPassResult(0, 0, 0), await _factory.SendEmailsAsync());

        var sent = Assert.Single(_factory.Transport.Sent);
        Assert.Equal("asha@example.com", sent.ToAddress);
        Assert.Contains("add your first product", sent.TextBody, StringComparison.Ordinal);

        using var db = _factory.Db();
        var row = await db.EmailMessages.SingleAsync();
        Assert.Equal(EmailStatus.Sent, row.Status);
        Assert.Equal(1, row.Attempts);
        Assert.Equal(_factory.Time.GetUtcNow(), row.SentAt);
    }

    [Fact]
    public async Task Failed_send_is_retried_after_the_back_off()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));
        _factory.Transport.FailNext = 1;

        Assert.Equal(new Email.EmailPassResult(0, 1, 0), await _factory.SendEmailsAsync());
        using (var db = _factory.Db())
        {
            var row = await db.EmailMessages.SingleAsync();
            Assert.Equal(EmailStatus.Pending, row.Status);
            Assert.Equal(1, row.Attempts);
            Assert.Contains("smtp down", row.LastError, StringComparison.Ordinal);
            Assert.Equal(_factory.Time.GetUtcNow() + TimeSpan.FromSeconds(5), row.NextAttemptAt);
        }

        // Not due yet.
        Assert.Equal(new Email.EmailPassResult(0, 0, 0), await _factory.SendEmailsAsync());

        _factory.Time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(new Email.EmailPassResult(1, 0, 0), await _factory.SendEmailsAsync());
        using (var db = _factory.Db())
        {
            var row = await db.EmailMessages.SingleAsync();
            Assert.Equal(EmailStatus.Sent, row.Status);
            Assert.Equal(2, row.Attempts);
            Assert.Null(row.LastError);
        }
    }

    [Fact]
    public async Task Email_is_marked_failed_after_the_last_attempt()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));
        _factory.Transport.FailNext = int.MaxValue;

        for (var i = 0; i < 6; i++)
        {
            await _factory.SendEmailsAsync();
            _factory.Time.Advance(TimeSpan.FromMinutes(10));
        }
        Assert.Equal(new Email.EmailPassResult(0, 0, 0), await _factory.SendEmailsAsync());

        using var db = _factory.Db();
        var row = await db.EmailMessages.SingleAsync();
        Assert.Equal(EmailStatus.Failed, row.Status);
        Assert.Equal(6, row.Attempts);
        Assert.Empty(_factory.Transport.Sent);
        // The in-app notification is unaffected by the e-mail failure.
        Assert.Equal(1, await db.Notifications.CountAsync());
    }
}
