using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Helpdesk.Server.Notifications;

public record EmailMessage(
    string To,
    string Subject,
    string? TextBody = null,
    string? HtmlBody = null,
    string? From = null,
    string? FromName = null);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

public sealed class NoopEmailSender(ILogger<NoopEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        logger.LogInformation("[Email:noop] To={To} Subject={Subject}", message.To, message.Subject);
        return Task.CompletedTask;
    }
}

public sealed class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = false; // implicit SSL on 465; otherwise STARTTLS
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? From { get; set; }
    public string? FromName { get; set; }
}

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private readonly SmtpOptions _opt = options.Value;

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_opt.Host))
            throw new InvalidOperationException("SMTP Host is not configured");

        var mime = new MimeMessage();
        var fromAddr = message.From ?? _opt.From ?? throw new InvalidOperationException("From address is required");
        mime.From.Add(new MailboxAddress(message.FromName ?? _opt.FromName, fromAddr));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;

        var bodyBuilder = new BodyBuilder();
        if (!string.IsNullOrWhiteSpace(message.HtmlBody)) bodyBuilder.HtmlBody = message.HtmlBody;
        if (!string.IsNullOrWhiteSpace(message.TextBody)) bodyBuilder.TextBody = message.TextBody;
        if (string.IsNullOrWhiteSpace(bodyBuilder.TextBody) && string.IsNullOrWhiteSpace(bodyBuilder.HtmlBody))
            bodyBuilder.TextBody = "(no content)";
        mime.Body = bodyBuilder.ToMessageBody();

        using var client = new SmtpClient();
        if (_opt.UseSsl)
            await client.ConnectAsync(_opt.Host, _opt.Port <= 0 ? 465 : _opt.Port, SecureSocketOptions.SslOnConnect, ct);
        else
            await client.ConnectAsync(_opt.Host, _opt.Port <= 0 ? 587 : _opt.Port, SecureSocketOptions.StartTlsWhenAvailable, ct);

        if (!string.IsNullOrWhiteSpace(_opt.Username))
        {
            await client.AuthenticateAsync(_opt.Username, _opt.Password, ct);
        }

        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);

        logger.LogInformation("[Email:smtp] Sent To={To} Subject={Subject}", message.To, message.Subject);
    }
}

