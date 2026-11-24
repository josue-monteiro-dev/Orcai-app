using System.Net;
using System.Net.Mail;
using Azure;
using Azure.Communication.Email;
using Azure.Identity;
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
        if (configuration["Email:ReplyTo"] is { Length: > 0 } replyTo) message.ReplyToList.Add(replyTo);
        await client.SendMailAsync(message, ct);
    }
}

/// <summary>
/// Azure Communication Services, signed in with the API's managed identity. <c>Email:From</c> is a sender address of a
/// domain linked to the resource (e.g. DoNotReply@xxxx.azurecomm.net).
/// </summary>
public sealed class AcsEmailSender(IConfiguration configuration) : IEmailSender
{
    private readonly EmailClient client = new(new Uri(configuration["Email:AcsEndpoint"]!), new DefaultAzureCredential());

    public async Task Send(string recipient, string subject, string body, CancellationToken ct)
    {
        var from = configuration["Email:From"];
        if (string.IsNullOrWhiteSpace(from)) throw new InvalidOperationException("Configure Email:From para enviar e-mails.");
        var message = new EmailMessage(from, recipient, new EmailContent(subject) { PlainText = body });
        if (configuration["Email:ReplyTo"] is { Length: > 0 } replyTo) message.ReplyTo.Add(new EmailAddress(replyTo));
        // Started: the service accepted the message; delivery is not awaited.
        await client.SendAsync(WaitUntil.Started, message, ct);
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
