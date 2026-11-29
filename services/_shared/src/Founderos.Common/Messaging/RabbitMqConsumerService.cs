using System.Text.Json;
using Founderos.Common.Correlation;
using Founderos.Common.Events;
using Founderos.Common.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Founderos.Common.Messaging;

/// <summary>
/// Consumes one durable queue bound to the registered event types. Each message is dispatched through
/// <see cref="EventDispatcher{TContext}"/> (idempotent) and acknowledged after the commit.
/// A failing message is redelivered once; if it fails again it goes to <c>&lt;queue&gt;.dlq</c>.
/// A body that is not a valid envelope goes straight to the dead-letter queue.
/// </summary>
internal sealed class RabbitMqConsumerService<TContext>(
    string queue,
    EventDispatcher<TContext> dispatcher,
    RabbitMqConnection connection,
    IOptions<MessagingOptions> options,
    ILogger logger) : BackgroundService
    where TContext : DbContext
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);
    private IChannel? _channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var backoff = TimeSpan.FromSeconds(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _channel = await StartConsumingAsync(stoppingToken);
                logger.LogInformation("Consuming {Queue} for {EventTypes}", queue, string.Join(", ", dispatcher.EventTypes));
                // Automatic recovery restores the channel and consumer after a broker restart.
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not start consumer for {Queue}; retrying in {Delay}", queue, backoff);
                try
                {
                    await Task.Delay(backoff, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                backoff = backoff * 2 < MaxBackoff ? backoff * 2 : MaxBackoff;
            }
        }
    }

    private async Task<IChannel> StartConsumingAsync(CancellationToken ct)
    {
        var o = options.Value;
        var conn = await connection.GetAsync(ct);
        var channel = await conn.CreateChannelAsync(cancellationToken: ct);

        await channel.ExchangeDeclareAsync(o.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(o.DeadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);

        var deadLetterQueue = queue + ".dlq";
        await channel.QueueDeclareAsync(deadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(deadLetterQueue, o.DeadLetterExchange, routingKey: queue, cancellationToken: ct);

        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = o.DeadLetterExchange,
                ["x-dead-letter-routing-key"] = queue,
            },
            cancellationToken: ct);
        foreach (var type in dispatcher.EventTypes)
        {
            await channel.QueueBindAsync(queue, o.Exchange, routingKey: type, cancellationToken: ct);
        }

        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: o.ConsumerPrefetch, global: false, cancellationToken: ct);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => OnMessageAsync(channel, delivery, ct);
        await channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer, cancellationToken: ct);
        return channel;
    }

    internal async Task OnMessageAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        EventEnvelope envelope;
        try
        {
            envelope = EventEnvelope.Parse(delivery.Body.Span);
        }
        catch (JsonException ex)
        {
            FounderosMetrics.EventsConsumed.WithLabels(delivery.RoutingKey, "invalid").Inc();
            logger.LogError(ex, "Message {MessageId} on {Queue} is not a valid event envelope; dead-lettering it",
                delivery.BasicProperties.MessageId, queue);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, ct);
            return;
        }

        var previous = CorrelationId.Current;
        CorrelationId.Current = envelope.CorrelationId;
        using var scope = logger.BeginScope(new LogScope(
            new KeyValuePair<string, object>(CorrelationId.LogKey, envelope.CorrelationId),
            new KeyValuePair<string, object>("EventId", envelope.Id),
            new KeyValuePair<string, object>("EventType", envelope.Type)));
        try
        {
            var result = await dispatcher.DispatchAsync(envelope, ct);
            FounderosMetrics.EventsConsumed.WithLabels(envelope.Type, result.ToString().ToLowerInvariant()).Inc();
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            FounderosMetrics.EventsConsumed.WithLabels(envelope.Type, "failed").Inc();
            // First failure: requeue once. Second failure: dead-letter, so one bad event cannot block the queue.
            var requeue = !delivery.Redelivered;
            logger.LogError(ex, "Handling event {EventId} failed; {Action}", envelope.Id, requeue ? "requeueing once" : "dead-lettering");
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: requeue, ct);
        }
        finally
        {
            CorrelationId.Current = previous;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }
    }
}
