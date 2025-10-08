using System.Text.Json.Nodes;
using FluentAssertions;
using Helpdesk.Server.AI;
using Helpdesk.Server.Data;
using Helpdesk.Server.Knowledge;
using Helpdesk.Server.Notifications;
using Helpdesk.Server.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Tests.AI;

public class AiTriageServiceTests
{
    public sealed class FakeAiClient : IOpenAiClient
    {
        private readonly string _content;
        public FakeAiClient(string content) => _content = content;
        public Task<JsonObject> ChatAsync(JsonObject request, CancellationToken cancellationToken = default)
        {
            var obj = new JsonObject
            {
                ["choices"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["message"] = new JsonObject { ["content"] = _content }
                    }
                }
            };
            return Task.FromResult(obj);
        }
    }

    public sealed class NoopAudit : IAuditLogger
    {
        public void Log(string action, object? details = null) { /* no-op */ }
    }

    public sealed class CapturingAudit : IAuditLogger
    {
        public string? LastAction { get; private set; }
        public object? LastDetails { get; private set; }
        public void Log(string action, object? details = null)
        {
            LastAction = action;
            LastDetails = details;
        }
    }

    public sealed class NoopRealtime : IRealtimeNotifier
    {
        public Task NotifyTicketAssignedAsync(Guid userId, string message, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyTicketUpdatedAsync(Guid customerAccountId, string message, CancellationToken ct = default) => Task.CompletedTask;
    }

    public static ApplicationDbContext CreateContext()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conn).Options;
        var db = new ApplicationDbContext(opts);
        db.Database.Migrate();
        return db;
    }

    [Fact]
    public async Task Processes_New_Ticket_Adds_Internal_AI_Comment()
    {
        using var db = CreateContext();

        // Arrange account, ticket, and AI agent profile
        var account = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var ticket = new Ticket { CustomerAccountId = account.Id, Number = 1, Title = "VPN not connecting", Description = "Fails with error 720" };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        var aiUser = new ApplicationUser { UserName = "ai-bot@example.com" };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Tier1 Bot", IsEnabled = true });
        db.SaveChanges();

        // Fake AI returns a comment action
        var ai = new FakeAiClient("{\n  \"action\": \"comment\",\n  \"content\": \"Try restarting the VPN service.\"\n}");
        var search = new DefaultKnowledgeSearchService(db);
        var svc = new AiTriageService(
            db,
            ai,
            search,
            new NoopAudit(),
            new NoopRealtime(),
            new Helpdesk.Server.Security.SensitiveDataRedactor(),
            Microsoft.Extensions.Options.Options.Create(new Helpdesk.Server.AI.AiSafetyOptions()),
            new LoggerFactory().CreateLogger<AiTriageService>());

        // Act
        var count = await svc.ProcessAsync(10);

        // Assert
        count.Should().Be(1);
        var updated = db.Tickets.Include(t => t.Messages).First(t => t.Id == ticket.Id);
        updated.Messages.Should().HaveCount(1);
        updated.Messages[0].AuthorType.Should().Be(MessageAuthorType.AI);
        updated.Messages[0].Visibility.Should().Be(MessageVisibility.Private);
        updated.Messages[0].Body.Should().Contain("AI action: comment");
    }
}

public class AiTriageAuditTests
{
    [Fact]
    public async Task Audit_includes_ai_user_and_action_details()
    {
        // Arrange in-memory DB
        using var db = AiTriageServiceTests.CreateContext();

        var account = new Helpdesk.Server.Data.CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var ticket = new Helpdesk.Server.Data.Ticket { CustomerAccountId = account.Id, Number = 1, Title = "Printer issue" };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        var aiUser = new Helpdesk.Server.Data.ApplicationUser { UserName = "ai-bot@example.com" };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new Helpdesk.Server.Data.AiAgentProfile { UserId = aiUser.Id, Name = "AI Tier1 Bot", IsEnabled = true });
        db.SaveChanges();

        var ai = new AiTriageServiceTests.FakeAiClient("{\n  \"action\": \"comment\",\n  \"content\": \"Hello from AI, this is a sufficiently long suggestion to clear the low-confidence heuristic.\",\n  \"kbLinks\": [\"https://kb/item1\"],\n  \"reason\": \"triage\",\n  \"confidence\": 0.9\n}");
        var audit = new AiTriageServiceTests.CapturingAudit();
        var svc = new Helpdesk.Server.AI.AiTriageService(
            db,
            ai,
            new Helpdesk.Server.Knowledge.DefaultKnowledgeSearchService(db),
            audit,
            new AiTriageServiceTests.NoopRealtime(),
            new Helpdesk.Server.Security.SensitiveDataRedactor(),
            Microsoft.Extensions.Options.Options.Create(new Helpdesk.Server.AI.AiSafetyOptions()),
            new Microsoft.Extensions.Logging.LoggerFactory().CreateLogger<Helpdesk.Server.AI.AiTriageService>());

        // Act
        _ = await svc.ProcessAsync(5);

        // Assert
        audit.LastAction.Should().Be("ai.triage.action");
        audit.LastDetails.Should().NotBeNull();
        var json = System.Text.Json.JsonSerializer.Serialize(audit.LastDetails);
        json.Should().Contain("AiUserId");
        json.Should().Contain("comment");
        json.Should().Contain("Hello from AI");
    }
}
