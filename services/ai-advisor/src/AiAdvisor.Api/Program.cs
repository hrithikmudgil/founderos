using AiAdvisor;
using AiAdvisor.Caching;
using AiAdvisor.Data;
using AiAdvisor.Endpoints;
using AiAdvisor.Jobs;
using AiAdvisor.Providers;
using Founderos.Common.Configuration;
using Founderos.Common.Hosting;
using Founderos.Common.Observability;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.AddFounderosDefaults("ai-advisor");
var ai = AiOptions.Load(builder.Configuration);

if (settings.DbConnection is null)
{
    throw new InvalidOperationException($"Invalid configuration for ai-advisor: {EnvNames.DbConnection} is not set.");
}
if (ai.UsesCache && settings.RedisUrl is null)
{
    throw new InvalidOperationException(
        $"Invalid configuration for ai-advisor: {EnvNames.RedisUrl} is not set, but {AiEnvNames.PipelineMode}={ai.PipelineMode} uses the result cache.");
}

builder.Services.AddSingleton(ai);
builder.Services.AddDbContext<AiDb>(o => o.UseNpgsql(settings.DbConnection));
var health = builder.Services.AddHealthChecks().AddFounderosDatabaseCheck<AiDb>();

if (ai.UsesCache)
{
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(RedisUrl.Parse(settings.RedisUrl!)));
    builder.Services.AddSingleton<IResultCache, RedisResultCache>();
    health.AddCheck<RedisHealthCheck>("redis", tags: [HealthTags.Ready]);
}
else
{
    builder.Services.AddSingleton<IResultCache, NoResultCache>();
}

// Providers available in A-07. B-05 registers GeminiProvider here; AI_PROVIDER_CHAIN decides which are used.
builder.Services.AddSingleton(Random.Shared);
builder.Services.AddSingleton<IAnalysisProvider, RulesProvider>();
builder.Services.AddSingleton<IAnalysisProvider, MockProvider>();
builder.Services.AddSingleton<ProviderChain>();

builder.Services.AddSingleton<JobSignal>();
builder.Services.AddScoped<AnalysisRunner>();
builder.Services.AddScoped<AnalysisService>();
builder.Services.AddSingleton<AnalysisWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AnalysisWorker>());

var app = builder.Build();
var chain = app.Services.GetRequiredService<ProviderChain>(); // fails at start-up if no provider is usable
app.Logger.LogInformation("AI pipeline mode {Mode}, providers {Providers}", ai.PipelineMode, string.Join(',', chain.Names));

app.UseFounderosDefaults();
app.MapAnalysisEndpoints();

await DatabaseMigrator.MigrateAsync(app.Services, app.Logger, app.Lifetime.ApplicationStopping);
await app.RunAsync();

/// <summary>Entry point; public so the API tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
