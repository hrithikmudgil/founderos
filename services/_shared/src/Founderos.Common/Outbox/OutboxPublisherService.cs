using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Founderos.Common.Messaging;

namespace Founderos.Common.Outbox;

/// <summary>Background loop that drains the outbox. Backs off (up to 30 s) while the broker or database fails.</summary>
internal sealed class OutboxPublisherService<TContext>(
    OutboxProcessor<TContext> processor,
    IOptions<MessagingOptions> options,
    ILogger<OutboxPublisherService<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var idle = options.Value.OutboxPollInterval;
        var backoff = idle;
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                var result = await processor.PublishPendingAsync(stoppingToken);
                if (result.Failed > 0)
                {
                    backoff = Min(backoff * 2, MaxBackoff);
                    delay = backoff;
                }
                else
                {
                    backoff = idle;
                    // A full batch means more may be waiting: go again at once.
                    delay = result.Published >= options.Value.OutboxBatchSize ? TimeSpan.Zero : idle;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                backoff = Min(backoff * 2, MaxBackoff);
                delay = backoff;
                logger.LogError(ex, "Outbox pass failed; retrying in {Delay}", delay);
            }

            if (delay > TimeSpan.Zero)
            {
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

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
