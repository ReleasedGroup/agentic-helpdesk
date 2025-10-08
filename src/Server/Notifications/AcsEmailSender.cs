using Azure;
using Azure.Communication.Email;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Options;

namespace Helpdesk.Server.Notifications;

public sealed class AcsEmailOptions
{
    public string? ConnectionString { get; set; }
    public string? Endpoint { get; set; }
    public bool UseManagedIdentity { get; set; } = false;
    public string? From { get; set; }
    public string? FromName { get; set; }
}

public sealed class AcsEmailSender(IOptions<AcsEmailOptions> options, ILogger<AcsEmailSender> logger) : IEmailSender
{
    private readonly AcsEmailOptions _opt = options.Value;

    private EmailClient CreateClient()
    {
        if (!string.IsNullOrWhiteSpace(_opt.ConnectionString))
        {
            return new EmailClient(_opt.ConnectionString);
        }
        if (!string.IsNullOrWhiteSpace(_opt.Endpoint))
        {
            if (_opt.UseManagedIdentity)
            {
                TokenCredential credential = new DefaultAzureCredential();
                return new EmailClient(new Uri(_opt.Endpoint), credential);
            }
            // Support SAS token pattern via Endpoint + SAS in query (rare). Prefer ConnectionString.
            return new EmailClient(new Uri(_opt.Endpoint), new DefaultAzureCredential());
        }
        throw new InvalidOperationException("ACS Email is not configured");
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var client = CreateClient();

        var from = message.From ?? _opt.From ?? throw new InvalidOperationException("From address is required for ACS email");

        var content = new EmailContent(message.Subject)
        {
            Html = string.IsNullOrWhiteSpace(message.HtmlBody) ? null : message.HtmlBody,
            PlainText = string.IsNullOrWhiteSpace(message.TextBody) ? (string?)null : message.TextBody
        };

        var recipients = new EmailRecipients([new EmailAddress(message.To)]);
        var mail = new Azure.Communication.Email.EmailMessage(from, recipients, content);

        var op = await client.SendAsync(WaitUntil.Completed, mail, ct);
        if (op.HasCompleted)
        {
            logger.LogInformation("[Email:acs] Sent To={To} Subject={Subject} OperationId={OperationId}", message.To, message.Subject, op.Id);
        }
        else
        {
            throw new InvalidOperationException("ACS email send did not complete");
        }
    }
}
