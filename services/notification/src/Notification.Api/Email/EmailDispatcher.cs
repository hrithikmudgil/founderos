using Microsoft.EntityFrameworkCore;
using Notifications.Data;

namespace Notifications.Email;

/// <summary>Result of one pass over the queued e-mails.</summary>
public readonly record struct EmailPassResult(int Sent, int Retried, int Failed)
{
    public int Total => Sent + Retried + Failed;
}

/// <summary>
/// Sends due e-mails from <c>email_messages</c> (oldest due first). Each message is saved right after its attempt,
/// so a crash repeats at most the one message in flight (at-least-once). A failure is retried with exponential
/// back-off; after <see cref="EmailOptions.MaxAttempts"/> the message is marked failed.
/// </summary>
public sealed class EmailDispatcher(
    NotificationDb db, IEmailTransport transport, EmailOptions options, TimeProvider time, ILogger<EmailDispatcher> logger)
{
    public async Task<EmailPassResult> SendDueAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var due = await db.EmailMessages
            .Where(m => m.Status == EmailStatus.Pending && m.NextAttemptAt <= now)
            .OrderBy(m => m.NextAttemptAt)
            .ThenBy(m => m.CreatedAt)
            .Take(options.BatchSize)
            .ToListAsync(ct);

        int sent = 0, retried = 0, failed = 0;
        foreach (var message in due)
        {
            ct.ThrowIfCancellationRequested();
            message.Attempts++;
            try
            {
                await transport.SendAsync(message, ct);
                message.Status = EmailStatus.Sent;
                message.SentAt = time.GetUtcNow();
                message.LastError = null;
                sent++;
                NotificationMetrics.Emails.WithLabels("sent").Inc();
                logger.LogInformation("E-mail {EmailId} sent (attempt {Attempt})", message.Id, message.Attempts);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                message.LastError = Truncate($"{ex.GetType().Name}: {ex.Message}", 2000);
                if (message.Attempts >= options.MaxAttempts)
                {
                    message.Status = EmailStatus.Failed;
                    failed++;
                    NotificationMetrics.Emails.WithLabels("failed").Inc();
                    logger.LogError(ex, "E-mail {EmailId} failed after {Attempts} attempts; giving up", message.Id, message.Attempts);
                }
                else
                {
                    var delay = options.RetryDelay(message.Attempts);
                    message.NextAttemptAt = time.GetUtcNow() + delay;
                    retried++;
                    NotificationMetrics.Emails.WithLabels("retry").Inc();
                    logger.LogWarning(ex, "E-mail {EmailId} attempt {Attempt} failed; retrying in {Delay}",
                        message.Id, message.Attempts, delay);
                }
            }

            await db.SaveChangesAsync(CancellationToken.None);
        }

        return new EmailPassResult(sent, retried, failed);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>Background loop around <see cref="EmailDispatcher"/>. Runs only when <c>SMTP_HOST</c> is set.</summary>
internal sealed class EmailSenderService(
    IServiceScopeFactory scopes, EmailOptions options, ILogger<EmailSenderService> logger) : BackgroundService
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("E-mail sender started (SMTP {Host}:{Port})", options.Host, options.Port);
        var backoff = options.PollInterval;
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<EmailDispatcher>().SendDueAsync(stoppingToken);
                backoff = options.PollInterval;
                delay = result.Total >= options.BatchSize ? TimeSpan.Zero : options.PollInterval;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Usually the database is not reachable yet.
                backoff = backoff * 2 < MaxBackoff ? backoff * 2 : MaxBackoff;
                delay = backoff;
                logger.LogError(ex, "E-mail pass failed; retrying in {Delay}", delay);
            }

            if (delay <= TimeSpan.Zero) continue;
            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
