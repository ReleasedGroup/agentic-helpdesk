using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Server.Notifications;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Helpdesk.Tests.Services;

public class EmailDispatcherTests
{
    private static ServiceProvider BuildProvider(string dbPath, IEmailSender sender)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddDebug());
        services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={dbPath}"));
        services.AddScoped<IEmailSender>(_ => sender);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Processes_Pending_Emails_Successfully()
    {
        var dbPath = $"./email-dispatch-{Guid.NewGuid()}.db";
        var fake = new FakeEmailSender();
        await using var sp = BuildProvider(dbPath, fake);
        // seed
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.Migrate();
            db.EmailOutbox.Add(new EmailOutbox { To = "user@example.com", Subject = "Hello", TextBody = "Hi" });
            db.EmailOutbox.Add(new EmailOutbox { To = "user2@example.com", Subject = "Hello 2", TextBody = "Hi 2" });
            await db.SaveChangesAsync();
        }

        var dispatcher = new EmailDispatcher(sp, sp.GetRequiredService<ILogger<EmailDispatcher>>());
        var processed = await dispatcher.ProcessBatchAsync(CancellationToken.None);
        processed.Should().Be(2);

        using var scope2 = sp.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var states = await db2.EmailOutbox.Select(e => e.State).ToListAsync();
        states.Should().OnlyContain(s => s == EmailOutboxState.Sent);
        fake.Sent.Should().Be(2);
    }

    [Fact]
    public async Task Retries_On_Failure_Sets_NextAttempt()
    {
        var dbPath = $"./email-dispatch-{Guid.NewGuid()}.db";
        var fake = new FakeEmailSender(failPredicate: m => m.Subject.Contains("FAIL", StringComparison.OrdinalIgnoreCase));
        await using var sp = BuildProvider(dbPath, fake);
        // seed
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.Migrate();
            db.EmailOutbox.Add(new EmailOutbox { To = "user@example.com", Subject = "FAIL once", TextBody = "Hi" });
            await db.SaveChangesAsync();
        }

        var dispatcher = new EmailDispatcher(sp, sp.GetRequiredService<ILogger<EmailDispatcher>>());
        var processed = await dispatcher.ProcessBatchAsync(CancellationToken.None);
        processed.Should().Be(0);

        using var scope2 = sp.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var e = await db2.EmailOutbox.FirstAsync();
        e.State.Should().Be(EmailOutboxState.Pending);
        e.Attempts.Should().Be(1);
        e.NextAttemptAt.Should().BeAfter(DateTime.UtcNow.AddSeconds(1));
        e.LastError.Should().NotBeNullOrWhiteSpace();
    }

    private sealed class FakeEmailSender(Func<EmailMessage, bool>? failPredicate = null) : IEmailSender
    {
        private readonly Func<EmailMessage, bool> _failPredicate = failPredicate ?? (_ => false);
        public int Sent { get; private set; }
        public Task SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            if (_failPredicate(message)) throw new InvalidOperationException("fail requested");
            Sent++;
            return Task.CompletedTask;
        }
    }

    // No IHostApplicationLifetime needed for EmailDispatcher tests now.
}
