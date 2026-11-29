using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Founderos.Common.Auth;
using Founderos.Common.Correlation;
using Founderos.Common.Events;
using Founderos.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using ProductFeedback.Domain;

namespace ProductFeedback.Tests;

public sealed class ApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static object Body(string name = "AgriSense", string category = "agritech", string[]? goals = null) => new
    {
        name,
        tagline = "Soil sensors for small farms",
        description = "Cheap soil moisture sensors with an SMS dashboard.",
        category,
        targetMarket = "rural",
        goals = goals ?? ["validate-idea", "raise-funding"],
        websiteUrl = "https://agrisense.example",
    };

    private static async Task<ProductResponse> CreateAsync(HttpClient client, object? body = null)
    {
        var response = await client.PostAsJsonAsync("/api/products", body ?? Body());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProductResponse>())!;
    }

    private static async Task<HttpResponseMessage> PostWithKeyAsync(HttpClient client, string key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private static JsonElement Problem(HttpResponseMessage r)
    {
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        return r.Content.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult();
    }

    private List<OutboxMessage> Outbox()
    {
        using var db = _factory.Db();
        return db.Set<OutboxMessage>().AsNoTracking().Where(m => m.Type == ProductEvents.ProductCreated).ToList();
    }

    [Fact]
    public async Task Anonymous_requests_are_401()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/lookups")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/products", Body())).StatusCode);
    }

    [Fact]
    public async Task Health_endpoints_are_anonymous()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/metrics")).StatusCode);
    }

    [Fact]
    public async Task Lookups_return_every_list()
    {
        var client = _factory.User(Roles.Investor).Client;
        var all = (await client.GetFromJsonAsync<LookupsResponse>("/api/lookups"))!;
        Assert.Equal(Lookups.Categories, all.Categories);
        Assert.Equal(Lookups.TargetMarkets, all.TargetMarkets);
        Assert.Equal(Lookups.BusinessGoals, all.BusinessGoals);
        Assert.Equal(Lookups.Perspectives, all.Perspectives);

        var perspectives = (await client.GetFromJsonAsync<List<LookupItem>>("/api/lookups/perspectives"))!;
        Assert.Equal(5, perspectives.Count);
        var markets = (await client.GetFromJsonAsync<List<LookupItem>>("/api/lookups/Target-Markets"))!;
        Assert.Equal(Lookups.TargetMarkets, markets);

        var unknown = await client.GetAsync("/api/lookups/colours");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Problem(unknown);
    }

    [Fact]
    public async Task Create_returns_201_with_location_and_stages_product_created()
    {
        var founder = _factory.User();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = JsonContent.Create(Body(category: "AgriTech")) };
        request.Headers.Add(CorrelationId.HeaderName, "corr-product-1");
        var response = await founder.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var product = (await response.Content.ReadFromJsonAsync<ProductResponse>())!;
        Assert.Equal($"/api/products/{product.Id}", response.Headers.Location?.ToString());
        Assert.Equal(founder.UserId, product.OwnerId);
        Assert.Equal("agritech", product.Category);
        Assert.Equal(["validate-idea", "raise-funding"], product.Goals);
        Assert.Equal(product.CreatedAt, product.UpdatedAt);

        using (var db = _factory.Db())
        {
            var row = await db.Products.SingleAsync();
            Assert.Equal(founder.TenantId, row.TenantId);
        }

        var message = Assert.Single(Outbox());
        var envelope = EventEnvelope.Parse(System.Text.Encoding.UTF8.GetBytes(message.Payload));
        Assert.Equal("product-feedback", envelope.Producer);
        Assert.Equal("corr-product-1", envelope.CorrelationId);
        Assert.Equal(founder.TenantId.ToString(), envelope.TenantId);
        var data = envelope.GetData<ProductCreatedV1>();
        Assert.Equal(product.Id.ToString(), data.ProductId);
        Assert.Equal(founder.UserId.ToString(), data.OwnerId);
        Assert.Equal(product.CreatedAt, data.CreatedAt);
        ContractTests.AssertMatchesSchema(ProductEvents.ProductCreated, envelope.Data);
    }

    [Theory]
    [InlineData(Roles.Investor)]
    [InlineData(Roles.Mentor)]
    public async Task Only_founders_can_create(string role)
    {
        var response = await _factory.User(role).Client.PostAsJsonAsync("/api/products", Body());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Problem(response);
        Assert.Empty(Outbox());
    }

    [Fact]
    public async Task Invalid_create_is_400_with_errors_and_no_event()
    {
        var response = await _factory.User().Client.PostAsJsonAsync("/api/products",
            new { name = "", category = "crypto", targetMarket = "b2c", goals = new[] { "grow-revenue", "nope" }, websiteUrl = "not a url" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = Problem(response).GetProperty("errors");
        foreach (var field in new[] { "name", "category", "goals[1]", "websiteUrl" })
        {
            Assert.True(errors.TryGetProperty(field, out _), field);
        }
        Assert.False(errors.TryGetProperty("targetMarket", out _));
        Assert.Empty(Outbox());
    }

    [Fact]
    public async Task Malformed_json_is_400_problem()
    {
        var response = await _factory.User().Client.PostAsync("/api/products",
            new StringContent("{not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Problem(response);
    }

    [Fact]
    public async Task Products_are_tenant_scoped()
    {
        var asha = _factory.User();
        var ravi = _factory.User();
        var product = await CreateAsync(asha.Client);

        Assert.Equal(HttpStatusCode.NotFound, (await ravi.Client.GetAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ravi.Client.PutAsJsonAsync($"/api/products/{product.Id}", Body("Stolen"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ravi.Client.DeleteAsync($"/api/products/{product.Id}")).StatusCode);
        var page = (await ravi.Client.GetFromJsonAsync<ProductPage>("/api/products"))!;
        Assert.Empty(page.Items);
        Assert.Equal(0, page.Total);

        var mine = (await asha.Client.GetFromJsonAsync<ProductResponse>($"/api/products/{product.Id}"))!;
        Assert.Equal("AgriSense", mine.Name);
    }

    [Fact]
    public async Task List_is_newest_first_and_paged()
    {
        var founder = _factory.User();
        var created = new List<ProductResponse>();
        for (var i = 1; i <= 3; i++)
        {
            created.Add(await CreateAsync(founder.Client, Body($"Product {i}")));
            await Task.Delay(5);
        }

        var first = (await founder.Client.GetFromJsonAsync<ProductPage>("/api/products?limit=2"))!;
        Assert.Equal(3, first.Total);
        Assert.Equal(2, first.Limit);
        Assert.Equal(["Product 3", "Product 2"], first.Items.Select(p => p.Name));
        var second = (await founder.Client.GetFromJsonAsync<ProductPage>("/api/products?limit=2&offset=2"))!;
        Assert.Equal(["Product 1"], second.Items.Select(p => p.Name));

        var bad = await founder.Client.GetAsync("/api/products?limit=0&offset=-1");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var errors = Problem(bad).GetProperty("errors");
        Assert.True(errors.TryGetProperty("limit", out _));
        Assert.True(errors.TryGetProperty("offset", out _));
    }

    [Fact]
    public async Task Put_replaces_the_product()
    {
        var founder = _factory.User();
        var product = await CreateAsync(founder.Client);
        await Task.Delay(5);

        var response = await founder.Client.PutAsJsonAsync($"/api/products/{product.Id}",
            new { name = "AgriSense Pro", category = "hardware-iot", targetMarket = "b2b-smb" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<ProductResponse>())!;
        Assert.Equal("AgriSense Pro", updated.Name);
        Assert.Equal("hardware-iot", updated.Category);
        Assert.Null(updated.Tagline);
        Assert.Null(updated.WebsiteUrl);
        Assert.Empty(updated.Goals);
        Assert.Equal(product.CreatedAt, updated.CreatedAt);
        Assert.True(updated.UpdatedAt > product.UpdatedAt);

        var reread = (await founder.Client.GetFromJsonAsync<ProductResponse>($"/api/products/{product.Id}"))!;
        Assert.Equal(updated, reread with { Goals = updated.Goals });
        Assert.Empty(reread.Goals);

        var invalid = await founder.Client.PutAsJsonAsync($"/api/products/{product.Id}", new { name = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Delete_removes_the_product()
    {
        var founder = _factory.User();
        var product = await CreateAsync(founder.Client);

        Assert.Equal(HttpStatusCode.NoContent, (await founder.Client.DeleteAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await founder.Client.GetAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await founder.Client.DeleteAsync($"/api/products/{product.Id}")).StatusCode);
    }

    [Fact]
    public async Task Unknown_or_malformed_id_is_404()
    {
        var client = _factory.User().Client;
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/products/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/products/not-a-guid")).StatusCode);
    }

    [Fact]
    public async Task Idempotency_key_replays_the_first_product()
    {
        var founder = _factory.User();
        var first = await PostWithKeyAsync(founder.Client, "key-1", Body());
        var second = await PostWithKeyAsync(founder.Client, "key-1", Body(name: "  AgriSense ", category: "AGRITECH"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal("true", second.Headers.GetValues("Idempotent-Replayed").Single());
        var a = (await first.Content.ReadFromJsonAsync<ProductResponse>())!;
        var b = (await second.Content.ReadFromJsonAsync<ProductResponse>())!;
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(first.Headers.Location, second.Headers.Location);

        using (var db = _factory.Db())
        {
            Assert.Equal(1, await db.Products.CountAsync());
        }
        Assert.Single(Outbox());

        // Keys are per tenant: another founder may use the same key.
        var other = await PostWithKeyAsync(_factory.User().Client, "key-1", Body());
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        Assert.NotEqual(a.Id, (await other.Content.ReadFromJsonAsync<ProductResponse>())!.Id);
    }

    [Fact]
    public async Task Idempotency_key_with_a_different_body_is_422()
    {
        var founder = _factory.User();
        await PostWithKeyAsync(founder.Client, "key-2", Body());
        var response = await PostWithKeyAsync(founder.Client, "key-2", Body(name: "Something else"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Problem(response);
        Assert.Single(Outbox());
    }

    [Fact]
    public async Task Replaying_a_key_after_delete_is_409()
    {
        var founder = _factory.User();
        var created = (await (await PostWithKeyAsync(founder.Client, "key-3", Body())).Content.ReadFromJsonAsync<ProductResponse>())!;
        await founder.Client.DeleteAsync($"/api/products/{created.Id}");
        var response = await PostWithKeyAsync(founder.Client, "key-3", Body());
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_idempotency_key_is_400()
    {
        var response = await PostWithKeyAsync(_factory.User().Client, "has space", Body());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(Problem(response).GetProperty("errors").TryGetProperty("Idempotency-Key", out _));
    }
}
