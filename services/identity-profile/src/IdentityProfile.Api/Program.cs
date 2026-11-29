using Founderos.Common.Auth;
using Founderos.Common.Configuration;
using Founderos.Common.Hosting;
using Founderos.Common.Messaging;
using Founderos.Common.Observability;
using IdentityProfile.Data;
using IdentityProfile.Domain;
using IdentityProfile.Endpoints;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.AddFounderosDefaults("identity-profile");

if (settings.DbConnection is null)
{
    throw new InvalidOperationException($"Invalid configuration for identity-profile: {EnvNames.DbConnection} is not set.");
}

builder.Services.AddDbContext<IdentityDb>(o => o.UseNpgsql(settings.DbConnection));
builder.Services.AddHealthChecks().AddFounderosDatabaseCheck<IdentityDb>();
builder.Services.AddFounderosMessaging(settings).AddOutbox<IdentityDb>();

builder.Services.AddSingleton(sp => new JwtTokenIssuer(settings, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<ProfileService>();

var app = builder.Build();
app.UseFounderosDefaults();
app.MapIdentityEndpoints();

await DatabaseMigrator.MigrateAsync(app.Services, app.Logger, app.Lifetime.ApplicationStopping);
await app.RunAsync();

/// <summary>Entry point; public so the API tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
