using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AiAdvisor.Domain;
using Founderos.Common.Auth;

namespace AiAdvisor.Tests;

public sealed class ApiTests : IDisposable
{
    private const string Path = "/api/ai/analyses";
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();

    private readonly List<ApiFactory> _factories = [];

    public void Dispose() => _factories.ForEach(f => f.Dispose());

    private ApiFactory Factory(string mode = "full", string chain = "rules", double mockErrorRate = 0)
    {
        var f = new ApiFactory(mode, chain, mockErrorRate);
        _factories.Add(f);
        return f;
    }

    private static object Body(string name = "KrishiLink", string[]? perspectives = null, Guid? productId = null) => new
    {
        productId,
        name,
        description = "A marketplace that connects 1200 farmers with local buyers.",
        category = "agritech",
        targetMarket = "rural",
        goals = new[] { "raise-funding" },
        perspectives,
    };

    private static async Task<AnalysisJobResponse> Job(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<AnalysisJobResponse>())!;

    private static async Task<JsonElement> Problem(HttpResponseMessage r)
    {
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Anonymous_requests_are_401_and_health_is_open()
    {
        var client = Factory().CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Path, Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"{Path}/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/readyz")).StatusCode);
    }

    [Fact]
    public async Task Post_returns_202_then_the_worker_completes_the_job()
    {
        var f = Factory(mode: "async");
        var client = f.Client(User, Tenant);
        var productId = Guid.NewGuid();

        var post = await client.PostAsJsonAsync(Path, Body(perspectives: ["design", "investor"], productId: productId));
        Assert.Equal(HttpStatusCode.Accepted, post.StatusCode);
        var queued = await Job(post);
        Assert.Equal(JobStatus.Queued, queued.Status);
        Assert.Equal(productId, queued.ProductId);
        Assert.Null(queued.Result);
        Assert.Equal($"{Path}/{queued.Id}", post.Headers.Location?.OriginalString);

        Assert.Equal(JobStatus.Queued, (await Job(await client.GetAsync($"{Path}/{queued.Id}"))).Status);
        Assert.Equal(1, await f.RunWorkerAsync());
        Assert.Equal(0, await f.RunWorkerAsync());

        var done = await Job(await client.GetAsync($"{Path}/{queued.Id}"));
        Assert.Equal(JobStatus.Completed, done.Status);
        Assert.Equal("rules", done.Provider);
        Assert.False(done.Cached);
        Assert.NotNull(done.CompletedAt);
        Assert.Equal(["design", "investor"], done.Result!.Perspectives.Select(p => p.Perspective));
    }

    [Fact]
    public async Task Response_has_the_documented_shape()
    {
        var f = Factory(mode: "sync");
        var json = await (await f.Client(User, Tenant).PostAsJsonAsync(Path, Body())).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            ["id", "status", "productId", "provider", "cached", "createdAt", "completedAt", "result", "error"],
            json.EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            ["summary", "marketSummary", "perspectives"],
            json.GetProperty("result").EnumerateObject().Select(p => p.Name));
        Assert.Equal(
            ["perspective", "suggestedChanges", "techniques"],
            json.GetProperty("result").GetProperty("perspectives")[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Sync_mode_answers_200_with_the_result_and_skips_the_cache()
    {
        var f = Factory(mode: "sync");
        var client = f.Client(User, Tenant);

        var first = await client.PostAsJsonAsync(Path, Body());
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var job = await Job(first);
        Assert.Equal(JobStatus.Completed, job.Status);
        Assert.Equal("rules", job.Provider);
        Assert.NotNull(job.Result);

        var second = await Job(await client.PostAsJsonAsync(Path, Body()));
        Assert.False(second.Cached);
        Assert.Empty(f.Cache.Entries);
    }

    [Fact]
    public async Task Repeated_input_is_served_from_the_cache_without_a_provider_call()
    {
        var f = Factory(mode: "full");
        var client = f.Client(User, Tenant);

        var first = await Job(await client.PostAsJsonAsync(Path, Body()));
        Assert.Equal(JobStatus.Queued, first.Status);
        await f.RunWorkerAsync();
        Assert.Single(f.Cache.Entries);
        Assert.Equal((0, 1), (f.Cache.Hits, f.Cache.Misses)); // one lookup per job, at creation

        // Same input with other whitespace, from another tenant: completed at once from the cache.
        var other = f.Client(Guid.NewGuid(), Guid.NewGuid());
        var post = await other.PostAsJsonAsync(Path, Body(name: "  KrishiLink "));
        Assert.Equal(HttpStatusCode.Accepted, post.StatusCode);
        var second = await Job(post);
        Assert.Equal(JobStatus.Completed, second.Status);
        Assert.True(second.Cached);
        Assert.Equal("rules", second.Provider);
        Assert.Equal(0, await f.RunWorkerAsync());

        // A different input is a miss.
        var third = await Job(await client.PostAsJsonAsync(Path, Body(name: "Other")));
        Assert.Equal(JobStatus.Queued, third.Status);
    }

    [Fact]
    public async Task Async_mode_does_not_use_the_cache()
    {
        var f = Factory(mode: "async");
        var client = f.Client(User, Tenant);
        await client.PostAsJsonAsync(Path, Body());
        await f.RunWorkerAsync();
        var second = await Job(await client.PostAsJsonAsync(Path, Body()));
        Assert.Equal(JobStatus.Queued, second.Status);
        Assert.Equal(0, f.Cache.Hits + f.Cache.Misses);
    }

    [Fact]
    public async Task Failing_mock_falls_back_to_rules()
    {
        var f = Factory(mode: "async", chain: "mock,rules", mockErrorRate: 1);
        var client = f.Client(User, Tenant);
        var job = await Job(await client.PostAsJsonAsync(Path, Body()));
        await f.RunWorkerAsync();
        Assert.Equal("rules", (await Job(await client.GetAsync($"{Path}/{job.Id}"))).Provider);
    }

    [Fact]
    public async Task Job_fails_when_every_provider_fails()
    {
        var f = Factory(mode: "async", chain: "mock", mockErrorRate: 1);
        var client = f.Client(User, Tenant);
        var job = await Job(await client.PostAsJsonAsync(Path, Body()));
        await f.RunWorkerAsync();
        var failed = await Job(await client.GetAsync($"{Path}/{job.Id}"));
        Assert.Equal(JobStatus.Failed, failed.Status);
        Assert.Contains("mock", failed.Error);
        Assert.Null(failed.Result);
    }

    [Fact]
    public async Task Mock_chain_answers_with_the_mock_provider()
    {
        var f = Factory(mode: "sync", chain: "mock");
        var job = await Job(await f.Client(User, Tenant).PostAsJsonAsync(Path, Body()));
        Assert.Equal("mock", job.Provider);
    }

    [Fact]
    public async Task Other_tenants_get_404()
    {
        var f = Factory(mode: "async");
        var job = await Job(await f.Client(User, Tenant).PostAsJsonAsync(Path, Body()));

        var response = await f.Client(User, Guid.NewGuid()).GetAsync($"{Path}/{job.Id}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await Problem(response);
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client(User, Tenant).GetAsync($"{Path}/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Only_founders_can_request_analyses()
    {
        var response = await Factory().Client(User, Tenant, Roles.Investor).PostAsJsonAsync(Path, Body());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await Problem(response);
    }

    [Fact]
    public async Task Validation_errors_are_400_problem_json()
    {
        var response = await Factory().Client(User, Tenant).PostAsJsonAsync(Path, new { name = "", category = "agritech" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await Problem(response);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("name", out _));
        Assert.True(errors.TryGetProperty("description", out _));
        Assert.True(errors.TryGetProperty("targetMarket", out _));
    }

    [Fact]
    public async Task Idempotency_key_replays_the_first_job()
    {
        var f = Factory(mode: "async");
        var client = f.Client(User, Tenant);

        HttpRequestMessage Request(object body)
        {
            var r = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(body) };
            r.Headers.Add("Idempotency-Key", "key-1");
            return r;
        }

        var first = await client.SendAsync(Request(Body()));
        var again = await client.SendAsync(Request(Body()));
        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        Assert.Equal("true", again.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal((await Job(first)).Id, (await Job(again)).Id);
        Assert.Equal(1, await f.RunWorkerAsync());

        var different = await client.SendAsync(Request(Body(name: "Other")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, different.StatusCode);
        await Problem(different);
    }

    [Fact]
    public async Task Worker_requeues_a_job_whose_lease_expired()
    {
        var f = Factory(mode: "async");
        var client = f.Client(User, Tenant);
        var job = await Job(await client.PostAsJsonAsync(Path, Body()));

        // Simulate a crash after the claim: running, started long ago.
        using (var db = f.Db())
        {
            var row = db.AnalysisJobs.Single(j => j.Id == job.Id);
            row.Status = JobStatus.Running;
            row.StartedAt = DateTimeOffset.UtcNow.AddHours(-1);
            row.Attempts = 1;
            db.SaveChanges();
        }

        Assert.Equal(1, await f.RunWorkerAsync());
        Assert.Equal(JobStatus.Completed, (await Job(await client.GetAsync($"{Path}/{job.Id}"))).Status);
        using var check = f.Db();
        Assert.Equal(2, check.AnalysisJobs.Single(j => j.Id == job.Id).Attempts);
    }

    [Fact]
    public async Task Metrics_show_the_active_modes_and_job_counters()
    {
        var f = Factory(mode: "sync");
        var client = f.Client(User, Tenant);
        await client.PostAsJsonAsync(Path, Body());
        var metrics = await (await client.GetAsync("/metrics")).Content.ReadAsStringAsync();
        Assert.Contains("founderos_mode{toggle=\"AI_PIPELINE_MODE\"", metrics);
        Assert.Contains("founderos_mode{toggle=\"AI_PROVIDER_CHAIN\"", metrics);
        Assert.Contains("founderos_ai_jobs_total{result=\"completed\"}", metrics);
        Assert.Contains("founderos_ai_provider_calls_total{provider=\"rules\",result=\"success\"}", metrics);
    }
}
