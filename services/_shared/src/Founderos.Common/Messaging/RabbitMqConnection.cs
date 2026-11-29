using Founderos.Common.Outbox;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Founderos.Common.Messaging;

/// <summary>
/// One shared, lazily opened RabbitMQ connection per service process (automatic recovery on).
/// Opening is retried on the next call if the broker is unavailable, so the service can start without it.
/// </summary>
internal sealed class RabbitMqConnection(string url, ServiceIdentity service, ILogger<RabbitMqConnection> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public bool IsOpen => _connection?.IsOpen == true;

    public async Task<IConnection> GetAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null) return _connection;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_connection is not null) return _connection;
            var factory = new ConnectionFactory
            {
                Uri = new Uri(url),
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true,
                ClientProvidedName = service.Name,
                RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
            };
            _connection = await factory.CreateConnectionAsync(cancellationToken);
            logger.LogInformation("Connected to RabbitMQ at {Host}", factory.HostName);
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
        _gate.Dispose();
    }
}
