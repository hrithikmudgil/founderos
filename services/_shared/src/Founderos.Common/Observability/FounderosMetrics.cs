using System.Collections.Concurrent;
using Prometheus;

namespace Founderos.Common.Observability;

/// <summary>Prometheus metrics owned by the shared library. HTTP request metrics come from prometheus-net.</summary>
public static class FounderosMetrics
{
    private static readonly ConcurrentDictionary<string, string> CurrentModes = new(StringComparer.Ordinal);
    private static readonly Lock ModeLock = new();

    private static readonly Gauge Mode = Metrics.CreateGauge(
        "founderos_mode",
        "Active experiment mode (1 for the active value of each toggle).",
        new GaugeConfiguration { LabelNames = ["toggle", "mode"] });

    internal static readonly Counter OutboxPublished = Metrics.CreateCounter(
        "founderos_outbox_published_total",
        "Outbox messages published to the broker.",
        new CounterConfiguration { LabelNames = ["type"] });

    internal static readonly Counter OutboxFailures = Metrics.CreateCounter(
        "founderos_outbox_publish_failures_total",
        "Failed attempts to publish an outbox message.");

    internal static readonly Counter EventsConsumed = Metrics.CreateCounter(
        "founderos_events_consumed_total",
        "Consumed events by result (handled, duplicate, ignored, failed, invalid).",
        new CounterConfiguration { LabelNames = ["type", "result"] });

    /// <summary>Marks <paramref name="mode"/> as the active value of <paramref name="toggle"/>.</summary>
    public static void SetMode(string toggle, string mode)
    {
        lock (ModeLock)
        {
            if (CurrentModes.TryGetValue(toggle, out var previous) && previous != mode)
            {
                Mode.RemoveLabelled(toggle, previous);
            }
            CurrentModes[toggle] = mode;
            Mode.WithLabels(toggle, mode).Set(1);
        }
    }
}
