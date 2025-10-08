using System.Text.Json.Nodes;
using FluentAssertions;
using Helpdesk.Server.AI;
using Helpdesk.Server.Data;
using Helpdesk.Server.Knowledge;
using Helpdesk.Server.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Tests.AI;

public class AiSafetyTests
{
    private static ApplicationDbContext CreateContext()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conn).Options;
        var db = new ApplicationDbContext(opts);
        db.Database.Migrate();
        return db;
    }

    private sealed class CapturingAiClient : IOpenAiClient
    {
        public string? LastUserContent { get; private set; }
        public Task<JsonObject> ChatAsync(JsonObject request, CancellationToken cancellationToken = default)
        {
            var content = request?["messages"]?[1]?["content"]?.ToString();
            LastUserContent = content;
            var obj = new JsonObject
            {
                ["choices"] = new JsonArray
                {
                    new JsonObject { ["message"] = new JsonObject { ["content"] = "{\n \"action\": \"comment\", \n \"content\": \"noted\", \n \"confidence\": 0.9\n}" } }
                }
            };
            return Task.FromResult(obj);
        }
    }

    private sealed class FakeKbService : Helpdesk.Server.Knowledge.IKnowledgeSearchService
    {
        private readonly IReadOnlyList<Helpdesk.Shared.Contracts.KnowledgeSearchResult> _results;
        public FakeKbService(IReadOnlyList<Helpdesk.Shared.Contracts.KnowledgeSearchResult> results) => _results = results;
        public Task<IReadOnlyList<Helpdesk.Shared.Contracts.KnowledgeSearchResult>> SearchAsync(Guid? customerAccountId, string query, string? tags = null, bool publishedOnly = true, int maxResults = 5, CancellationToken ct = default)
            => Task.FromResult(_results);
    }

    [Fact]
    public async Task Redacts_sensitive_text_before_LLM_call_and_escalates_when_detected()
    {
        using var db = CreateContext();

        var account = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var t = new Ticket { CustomerAccountId = account.Id, Number = 1, Title = "VPN login for john@example.com", Description = "password=Secret123 please help" };
        db.Tickets.Add(t);
        db.SaveChanges();

        var aiUser = new ApplicationUser { UserName = "ai-bot@example.com" };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Bot", IsEnabled = true });
        db.SaveChanges();

        var capturing = new CapturingAiClient();
        var safety = Microsoft.Extensions.Options.Options.Create(new AiSafetyOptions { MaxAiExchangesPerTicket = 3 });
        var svc = new AiTriageService(db, capturing, new DefaultKnowledgeSearchService(db), new AiTriageServiceTests.NoopAudit(), new AiTriageServiceTests.NoopRealtime(), new SensitiveDataRedactor(), safety, new Microsoft.Extensions.Logging.LoggerFactory().CreateLogger<AiTriageService>());

        // Act
        var processed = await svc.ProcessAsync(10);

        // Assert: escalated without sending raw sensitive content; ticket moved to Open and note added
        processed.Should().Be(1);
        var updated = db.Tickets.Include(x => x.Messages).First(x => x.Id == t.Id);
        updated.Status.Should().Be(TicketStatus.Open);
        updated.Messages.Should().HaveCount(1);
        updated.Messages[0].Body.Should().Contain("Sensitive content detected");
        capturing.LastUserContent.Should().BeNull();
    }

    [Fact]
    public async Task Low_confidence_response_is_deferred()
    {
        using var db = CreateContext();
        var account = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var t = new Ticket { CustomerAccountId = account.Id, Number = 1, Title = "Network intermittent", Description = "random drops" };
        db.Tickets.Add(t);
        db.SaveChanges();

        var aiUser = new ApplicationUser { UserName = "ai-bot@example.com" };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Bot", IsEnabled = true });
        db.SaveChanges();

        var low = new AiTriageServiceTests.FakeAiClient("{ \n \"action\": \"resolve\", \n \"reason\": \"maybe fixed\", \n \"confidence\": 0.2 } ");
        var safety = Microsoft.Extensions.Options.Options.Create(new AiSafetyOptions { ConfidenceThreshold = 0.6 });
        var svc = new AiTriageService(db, low, new DefaultKnowledgeSearchService(db), new AiTriageServiceTests.NoopAudit(), new AiTriageServiceTests.NoopRealtime(), new SensitiveDataRedactor(), safety, new Microsoft.Extensions.Logging.LoggerFactory().CreateLogger<AiTriageService>());

        var count = await svc.ProcessAsync(5);

        count.Should().Be(1);
        var updated = db.Tickets.Include(x => x.Messages).First(x => x.Id == t.Id);
        updated.Status.Should().Be(TicketStatus.Open);
        updated.Messages.Last().Body.Should().Contain("Low confidence");
    }

    [Fact]
    public async Task Context_includes_kb_results_when_available()
    {
        using var db = CreateContext();

        var account = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var t = new Ticket { CustomerAccountId = account.Id, Number = 42, Title = "Printer issue", Description = "won't print" };
        db.Tickets.Add(t);
        db.SaveChanges();

        var aiUser = new ApplicationUser { UserName = "ai-bot@example.com" };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Bot", IsEnabled = true });
        db.SaveChanges();

        var capturing = new CapturingAiClient();
        var fakeKb = new FakeKbService(new[]
        {
            new Helpdesk.Shared.Contracts.KnowledgeSearchResult(Guid.NewGuid(), "Replace toner", "If blank pages, replace toner.", "/public/kb/1", "Hardware", "printer", 10)
        });
        var svc = new AiTriageService(db, capturing, fakeKb, new AiTriageServiceTests.NoopAudit(), new AiTriageServiceTests.NoopRealtime(), new SensitiveDataRedactor(), Microsoft.Extensions.Options.Options.Create(new AiSafetyOptions()), new Microsoft.Extensions.Logging.LoggerFactory().CreateLogger<AiTriageService>());

        _ = await svc.ProcessAsync(5);

        capturing.LastUserContent.Should().NotBeNullOrWhiteSpace();
        capturing.LastUserContent!.Should().Contain("Relevant Knowledge Base:");
        capturing.LastUserContent!.Should().Contain("Replace toner");
        capturing.LastUserContent!.Should().Contain("/public/kb/");
    }

    [Fact]
    public async Task Truncates_large_ticket_content_before_sending_to_LLM()
    {
        using var db = CreateContext();

        var account = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var veryLong = new string('x', 8000);
        var t = new Ticket { CustomerAccountId = account.Id, Number = 7, Title = veryLong, Description = veryLong };
        db.Tickets.Add(t);
        db.SaveChanges();

        var aiUser = new ApplicationUser { UserName = "ai-bot@example.com" };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Bot", IsEnabled = true });
        db.SaveChanges();

        var capturing = new CapturingAiClient();
        var safety = Microsoft.Extensions.Options.Options.Create(new AiSafetyOptions { MaxPromptChars = 1000 });
        var svc = new AiTriageService(db, capturing, new DefaultKnowledgeSearchService(db), new AiTriageServiceTests.NoopAudit(), new AiTriageServiceTests.NoopRealtime(), new SensitiveDataRedactor(), safety, new Microsoft.Extensions.Logging.LoggerFactory().CreateLogger<AiTriageService>());

        _ = await svc.ProcessAsync(5);

        capturing.LastUserContent.Should().NotBeNullOrWhiteSpace();
        capturing.LastUserContent!.Length.Should().BeLessThan(5000); // far smaller than original
        capturing.LastUserContent.Should().Contain("[TRUNCATED]");
    }
}
