using Founderos.Common.Configuration;
using Founderos.Common.Hosting;
using Founderos.Common.Messaging;
using Founderos.Common.Observability;
using Microsoft.EntityFrameworkCore;
using ProductFeedback.Data;
using ProductFeedback.Domain;
using ProductFeedback.Endpoints;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.AddFounderosDefaults("product-feedback");

if (settings.DbConnection is null)
{
    throw new InvalidOperationException($"Invalid configuration for product-feedback: {EnvNames.DbConnection} is not set.");
}

builder.Services.AddDbContext<ProductDb>(o => o.UseNpgsql(settings.DbConnection));
builder.Services.AddHealthChecks().AddFounderosDatabaseCheck<ProductDb>();
builder.Services.AddFounderosMessaging(settings).AddOutbox<ProductDb>();

builder.Services.AddScoped<ProductService>();

var app = builder.Build();
app.UseFounderosDefaults();
app.MapProductEndpoints();

await DatabaseMigrator.MigrateAsync(app.Services, app.Logger, app.Lifetime.ApplicationStopping);
await app.RunAsync();

/// <summary>Entry point; public so the API tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
