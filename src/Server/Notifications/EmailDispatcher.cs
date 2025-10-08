using Helpdesk.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Server.Notifications;

public sealed class EmailDispatcher(IServiceProvider sp, ILogger<EmailDispatcher> logger) : BackgroundService
{
    // Exposed for tests
    public async Task<int> ProcessBatchAsync(CancellationToken stoppingToken)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();

        var now = DateTime.UtcNow;
        var items = await db.EmailOutbox
            .Where(e => e.State == EmailOutboxState.Pending && e.NextAttemptAt <= now)
            .OrderBy(e => e.CreatedAt)
            .Take(10)
            .ToListAsync(stoppingToken);

        var processed = 0;
        foreach (var e in items)
        {
            stoppingToken.ThrowIfCancellationRequested();
            e.State = EmailOutboxState.Sending;
            e.Attempts += 1;
            await db.SaveChangesAsync(stoppingToken);
            try
            {
                await sender.SendAsync(new EmailMessage(
                    To: e.To,
                    Subject: e.Subject,
                    TextBody: e.TextBody,
                    HtmlBody: e.HtmlBody,
                    From: e.From,
                    FromName: e.FromName), stoppingToken);

                e.State = EmailOutboxState.Sent;
                e.SentAt = DateTime.UtcNow;
                e.LastError = null;
                processed++;
            }
            catch (Exception ex)
            {
                // simple exponential backoff up to 30 minutes
                var delaySeconds = Math.Min(1800, (int)Math.Pow(2, Math.Min(6, e.Attempts)) * 5);
                e.State = EmailOutboxState.Pending;
                e.NextAttemptAt = DateTime.UtcNow.AddSeconds(delaySeconds);
                e.LastError = ex.GetType().Name + ": " + ex.Message;
                logger.LogWarning(ex, "Email send failed for {To}", e.To);
            }
            await db.SaveChangesAsync(stoppingToken);
        }
        return processed;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Jitter the initial delay on startup for smoother scale-out behavior
        var jitter = Random.Shared.Next(250, 750);
        try { await Task.Delay(jitter, stoppingToken); } catch { /* ignored */ }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var count = await ProcessBatchAsync(stoppingToken);
                // If nothing processed, wait a bit longer
                var delay = count == 0 ? TimeSpan.FromSeconds(3) : TimeSpan.FromMilliseconds(200);
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "EmailDispatcher loop error");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch { }
            }
        }
    }
}
