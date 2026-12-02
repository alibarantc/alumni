using System.Net;
using System.Net.Mail;
using Konekto.Business.Interfaces;

namespace Konekto.API.Providers;

public sealed class MailtrapProvider(IConfiguration configuration, ILogger<MailtrapProvider> logger) : IEmailProvider
{
    public async Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken = default)
    {
        try
        {
            var settings = configuration.GetSection("Mail");
            var username = settings["Username"];
            var password = settings["Password"];
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException("Mailtrap SMTP credentials are not configured.");

            using var message = new MailMessage(
                new MailAddress(settings["FromEmail"] ?? "noreply@konekto.edu.tr", settings["FromName"] ?? "Konekto"),
                new MailAddress(recipient))
            {
                Subject = subject,
                Body = body,
                IsBodyHtml = false,
                SubjectEncoding = System.Text.Encoding.UTF8,
                BodyEncoding = System.Text.Encoding.UTF8
            };
            using var smtp = new SmtpClient(settings["Host"] ?? "sandbox.smtp.mailtrap.io",
                settings.GetValue("Port", 2525))
            {
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(username, password),
                EnableSsl = true,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await smtp.SendMailAsync(message, timeout.Token);
        }
        catch (Exception ex)
        {
            // Never include credentials, recipient, message body or reset token in logs.
            logger.LogWarning("Mail delivery failed: {ErrorType}", ex.GetType().Name);
            throw;
        }
    }
}

