using Founderos.Common.Observability;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Founderos.Common.Messaging;

/// <summary>Readiness: healthy when the broker connection is (or can be) open.</summary>
internal sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(HealthTags.CheckTimeout);
            await connection.GetAsync(timeout.Token);
            return connection.IsOpen
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Broker connection is closed (recovering).");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Broker is unreachable.", ex);
        }
    }
}
