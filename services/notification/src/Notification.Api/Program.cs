using Founderos.Common.Configuration;
using Founderos.Common.Hosting;
using Founderos.Common.Messaging;
using Founderos.Common.Observability;
using Microsoft.EntityFrameworkCore;
using Notifications.Data;
using Notifications.Domain;
using Notifications.Email;
using Notifications.Endpoints;
using Notifications.Handlers;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.AddFounderosDefaults("notification");

if (settings.DbConnection is null)
{
    throw new InvalidOperationException($"Invalid configuration for notification: {EnvNames.DbConnection} is not set.");
}

builder.Services.AddDbContext<NotificationDb>(o => o.UseNpgsql(settings.DbConnection));
builder.Services.AddHealthChecks().AddFounderosDatabaseCheck<NotificationDb>();

builder.Services.AddFounderosMessaging(settings)
    .AddConsumer<NotificationDb>("notification", c => c
        .On<UserRegisteredHandler>(ConsumedEvents.UserRegistered));

var email = EmailOptions.Load(builder.Configuration);
builder.Services.AddSingleton(email);
builder.Services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
builder.Services.AddScoped<EmailDispatcher>();
if (email.Enabled)
{
    builder.Services.AddHostedService<EmailSenderService>();
}

builder.Services.AddScoped<Notifier>();
builder.Services.AddScoped<NotificationService>();

var app = builder.Build();
app.UseFounderosDefaults();
app.MapNotificationEndpoints();

if (!email.Enabled)
{
    app.Logger.LogWarning("{Variable} is not set: e-mail is off, only in-app notifications are created", EnvNames.SmtpHost);
}

await DatabaseMigrator.MigrateAsync(app.Services, app.Logger, app.Lifetime.ApplicationStopping);
await app.RunAsync();

/// <summary>Entry point; public so the API tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
