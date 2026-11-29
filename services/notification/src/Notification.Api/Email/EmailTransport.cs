using System.Net.Mail;
using System.Text;
using Notifications.Data;

namespace Notifications.Email;

/// <summary>Sends one e-mail. Throws on any failure; the caller decides about retries.</summary>
public interface IEmailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>
/// Plain SMTP without authentication or TLS, which is what Mailpit offers in development. A production relay
/// would need credentials and STARTTLS (out of scope for Tier 1).
/// </summary>
internal sealed class SmtpEmailTransport(EmailOptions options) : IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = false,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = (int)options.SendTimeout.TotalMilliseconds,
        };
        using var mail = new MailMessage
        {
            From = new MailAddress(EmailOptions.FromAddress, EmailOptions.FromName),
            Subject = message.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = message.TextBody,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false,
        };
        mail.To.Add(new MailAddress(message.ToAddress, message.ToName));
        // Lets a receiving system spot a repeat after a crash between "sent" and the database update.
        mail.Headers.Add("X-FounderOS-Message-Id", message.Id.ToString());

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.SendTimeout);
        await client.SendMailAsync(mail, timeout.Token);
    }
}
