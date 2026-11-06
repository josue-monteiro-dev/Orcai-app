using System.Net;
using System.Net.Mail;
using Orcai.Application;
namespace Orcai.Api.Utils;

public sealed class SmtpEmailSender(IConfiguration configuration) : IEmailSender
{
    public async Task Send(string recipient, string subject, string body, CancellationToken ct)
    {
        var host = configuration["Email:Host"];
        var from = configuration["Email:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Configure Email:Host e Email:From para enviar e-mails.");
        using var client = new SmtpClient(host, configuration.GetValue("Email:Port", 587)) { EnableSsl = configuration.GetValue("Email:EnableSsl", true) };
        var userName = configuration["Email:UserName"];
        if (!string.IsNullOrWhiteSpace(userName)) client.Credentials = new NetworkCredential(userName, configuration["Email:Password"]);
        using var message = new MailMessage(from, recipient, subject, body);
        await client.SendMailAsync(message, ct);
    }
}

/// <summary>Development only, when no SMTP server is configured: the message goes to the log so the flow can be used locally.</summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task Send(string recipient, string subject, string body, CancellationToken ct)
    {
        logger.LogInformation("E-mail não enviado (sem SMTP em desenvolvimento). Para {Recipient}: {Subject}\n{Body}", recipient, subject, body);
        return Task.CompletedTask;
    }
}
