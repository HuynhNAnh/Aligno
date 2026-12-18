using Aligno.Application.Interfaces;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Aligno.Infrastructure.Email;

public class EmailService : IEmailService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
    {
        var section = _configuration.GetSection("Email");
        var smtpHost = section["SmtpHost"];

        if (string.IsNullOrWhiteSpace(smtpHost))
        {
            _logger.LogInformation(
                "[DEV EMAIL] To: {To} | Subject: {Subject} | Body: {Body}",
                toEmail, subject, htmlBody);
            return;
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(section["FromName"] ?? "Aligno", section["FromAddress"] ?? "no-reply@aligno.app"));
            message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

            using var client = new SmtpClient();
            var port = section.GetValue("SmtpPort", 587);
            var useSsl = section.GetValue("UseSsl", true);
            await client.ConnectAsync(smtpHost, port, useSsl ? SecureSocketOptions.StartTlsWhenAvailable : SecureSocketOptions.None, ct);

            var username = section["Username"];
            var password = section["Password"] ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(username))
            {
                await client.AuthenticateAsync(username, password, ct);
            }

            await client.SendAsync(new MailKit.SendRequest(message), ct);
            await client.DisconnectAsync(true, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send SMTP email to {ToEmail} with subject {Subject}", toEmail, subject);
        }
    }
}
