using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notifications.Domain;

namespace Notifications.Tests;

public sealed class ApiTests : IDisposable
{
    private const string Path = "/api/notifications";
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static JsonElement Problem(HttpResponseMessage r)
    {
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        return r.Content.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult();
    }

    private async Task<List<NotificationResponse>> ListAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync(Path + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<NotificationResponse>>())!;
    }

    [Fact]
    public async Task Anonymous_requests_are_401()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsync($"{Path}/{Guid.NewGuid()}/read", null)).StatusCode);
    }

    [Fact]
    public async Task Health_and_metrics_are_anonymous()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
        var metrics = await client.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, metrics.StatusCode);
    }

    [Fact]
    public async Task Welcome_notification_is_listed_in_the_web_shape()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));
        var client = _factory.Client("u-1", "t-1");

        var json = await client.GetFromJsonAsync<JsonElement>(Path);
        var item = Assert.Single(json.EnumerateArray());
        Assert.Equal(["id", "type", "title", "body", "createdAt", "readAt"], item.EnumerateObject().Select(p => p.Name));
        Assert.Equal("welcome", item.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("readAt").ValueKind);
        Assert.Equal("2026-11-29T10:00:00+00:00", item.GetProperty("createdAt").GetString());
    }

    [Fact]
    public async Task Callers_see_only_their_own_notifications()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));
        await _factory.HandleAsync(Events.UserRegistered("u-2", "t-2"));

        Assert.Single(await ListAsync(_factory.Client("u-1", "t-1")));
        Assert.Single(await ListAsync(_factory.Client("u-2", "t-2")));
        // Same user id in another tenant, and another user in the same tenant, see nothing.
        Assert.Empty(await ListAsync(_factory.Client("u-1", "t-2")));
        Assert.Empty(await ListAsync(_factory.Client("u-3", "t-1")));
    }

    [Fact]
    public async Task List_is_newest_first_with_unread_filter_and_limit()
    {
        for (var i = 0; i < 3; i++)
        {
            await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1", displayName: $"N{i}"));
            _factory.Time.Advance(TimeSpan.FromMinutes(1));
        }
        var client = _factory.Client("u-1", "t-1");

        var all = await ListAsync(client);
        Assert.Equal(["Welcome to FounderOS, N2!", "Welcome to FounderOS, N1!", "Welcome to FounderOS, N0!"], all.Select(n => n.Title));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsync($"{Path}/{all[1].Id}/read", null)).StatusCode);

        var unread = await ListAsync(client, "?unread=true");
        Assert.Equal([all[0].Id, all[2].Id], unread.Select(n => n.Id));
        Assert.Equal(3, (await ListAsync(client, "?unread=false")).Count);
        Assert.Equal([all[0].Id], (await ListAsync(client, "?limit=1")).Select(n => n.Id));
    }

    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=201")]
    public async Task Invalid_limit_is_400_with_errors(string query)
    {
        var response = await _factory.Client("u-1", "t-1").GetAsync(Path + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(Problem(response).GetProperty("errors").TryGetProperty("limit", out _));
    }

    [Fact]
    public async Task Mark_read_sets_read_at_once()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));
        var client = _factory.Client("u-1", "t-1");
        var id = (await ListAsync(client)).Single().Id;

        _factory.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsync($"{Path}/{id}/read", null)).StatusCode);
        var firstRead = (await ListAsync(client)).Single().ReadAt;
        Assert.Equal(_factory.Time.GetUtcNow(), firstRead);

        _factory.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsync($"{Path}/{id}/read", null)).StatusCode);
        Assert.Equal(firstRead, (await ListAsync(client)).Single().ReadAt);
    }

    [Fact]
    public async Task Someone_elses_or_unknown_notification_is_404()
    {
        await _factory.HandleAsync(Events.UserRegistered("u-1", "t-1"));
        var id = (await ListAsync(_factory.Client("u-1", "t-1"))).Single().Id;

        foreach (var (user, tenant, target) in new[] { ("u-2", "t-1", id), ("u-1", "t-2", id), ("u-1", "t-1", Guid.NewGuid()) })
        {
            var response = await _factory.Client(user, tenant).PatchAsync($"{Path}/{target}/read", null);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Problem(response);
        }

        using var db = _factory.Db();
        Assert.Null((await db.Notifications.SingleAsync()).ReadAt);
    }
}
