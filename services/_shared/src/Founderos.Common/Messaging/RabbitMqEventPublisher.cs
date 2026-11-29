using System.Text;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Founderos.Common.Messaging;

/// <summary>Publishes persistent messages to the topic exchange with publisher confirms.</summary>
internal sealed class RabbitMqEventPublisher(RabbitMqConnection connection, IOptions<MessagingOptions> options)
    : IEventPublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync(OutgoingEvent message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);
            var properties = new BasicProperties
            {
                MessageId = message.Id.ToString("D"),
                Type = message.Type,
                CorrelationId = message.CorrelationId,
                ContentType = "application/json",
                ContentEncoding = "utf-8",
                DeliveryMode = DeliveryModes.Persistent,
                Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            };
            // With confirmation tracking on, this completes when the broker acks and throws on a nack.
            await channel.BasicPublishAsync(
                options.Value.Exchange, message.Type, mandatory: false, properties,
                Encoding.UTF8.GetBytes(message.Payload), cancellationToken);
        }
        catch
        {
            // Start from a fresh channel next time; a failed channel may be closed.
            await ResetChannelAsync();
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true }) return _channel;
        await ResetChannelAsync();

        var conn = await connection.GetAsync(cancellationToken);
        var channel = await conn.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await channel.ExchangeDeclareAsync(
            options.Value.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        _channel = channel;
        return channel;
    }

    private async Task ResetChannelAsync()
    {
        if (_channel is null) return;
        try
        {
            await _channel.DisposeAsync();
        }
        catch (Exception)
        {
            // Already broken; nothing else to do.
        }
        _channel = null;
    }

    public async ValueTask DisposeAsync()
    {
        await ResetChannelAsync();
        _gate.Dispose();
    }
}
