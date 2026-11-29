using Prometheus;

namespace Notifications;

/// <summary>Service metrics on <c>/metrics</c>, next to the shared HTTP and consumer metrics.</summary>
internal static class NotificationMetrics
{
    public static readonly Counter Created = Metrics.CreateCounter(
        "founderos_notifications_created_total",
        "In-app notifications created, by type.",
        new CounterConfiguration { LabelNames = ["type"] });

    public static readonly Counter Emails = Metrics.CreateCounter(
        "founderos_emails_total",
        "E-mail send attempts by result (sent, retry, failed) and e-mails skipped because SMTP is off (skipped).",
        new CounterConfiguration { LabelNames = ["result"] });
}
