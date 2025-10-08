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

public class AiObservabilityLoggingTests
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

    private sealed class FakeAiClient : IOpenAiClient
    {
        public Task<JsonObject> ChatAsync(JsonObject request, CancellationToken cancellationToken = default)
        {
            var obj = new JsonObject
            {
                ["choices"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["message"] = new JsonObject { ["content"] = "{\n\t\"action\":\"comment\",\n\t\"content\":\"ok\"\n}" }
                    }
                }
            };
            return Task.FromResult(obj);
        }
    }

    private sealed class NoopAudit : IAuditLogger { public void Log(string action, object? details = null) { } }
    private sealed class NoopRealtime : IRealtimeNotifier
    {
        public Task NotifyTicketAssignedAsync(Guid userId, string message, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyTicketUpdatedAsync(Guid customerAccountId, string message, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task Logs_include_decision_and_scopes_with_trace_and_ticket()
    {
        using var db = CreateContext();

        var account = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var ticket = new Ticket { CustomerAccountId = account.Id, Number = 1, Title = "Test", Description = "Body" };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        var aiUser = new ApplicationUser { UserName = "ai-bot@example.com" };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Tier1 Bot", IsEnabled = true });
        db.SaveChanges();

        var provider = new ListLoggerProvider();
        using var factory = LoggerFactory.Create(b => b.AddProvider(provider));
        var logger = factory.CreateLogger<AiTriageService>();

        var svc = new AiTriageService(
            db,
            new FakeAiClient(),
            new DefaultKnowledgeSearchService(db),
            new NoopAudit(),
            new NoopRealtime(),
            new SensitiveDataRedactor(),
            Microsoft.Extensions.Options.Options.Create(new AiSafetyOptions()),
            logger);

        _ = await svc.ProcessAsync(5);

        provider.Entries.Should().NotBeEmpty();
        var decision = provider.Entries.FirstOrDefault(e => e.Message.Contains("AI triage decision"));
        decision.Should().NotBeNull();
        decision!.Scopes.Any().Should().BeTrue();
        var flat = decision.Scopes.SelectMany(s => s).ToDictionary(kv => kv.Key, kv => kv.Value?.ToString());
        flat.Should().ContainKey("ai.ticketNumber");
        flat.Should().ContainKey("traceId");
    }
}

internal sealed class ListLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider? _scopes;
    public readonly List<LogEntry> Entries = new();

    public ILogger CreateLogger(string categoryName) => new ListLogger(categoryName, this);
    public void Dispose() { }
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    private sealed class ListLogger(string category, ListLoggerProvider owner) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var scopes = new List<Dictionary<string, object?>>();
            owner._scopes?.ForEachScope((s, acc) =>
            {
                if (s is IEnumerable<KeyValuePair<string, object?>> kvs)
                {
                    acc.Add(kvs.ToDictionary(kv => kv.Key, kv => kv.Value));
                }
            }, scopes);

            var message = formatter(state, exception);
            owner.Entries.Add(new LogEntry(logLevel, category, message, scopes));
        }
    }
}

internal sealed record LogEntry(LogLevel Level, string Category, string Message, List<Dictionary<string, object?>> Scopes);

internal sealed class NullScope : IDisposable
{
    public static readonly NullScope Instance = new();
    public void Dispose() { }
}

