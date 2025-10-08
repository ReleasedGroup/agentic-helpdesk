using System.Text.Json.Nodes;
using FluentAssertions;
using Helpdesk.Server.AI;
using Helpdesk.Server.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.IntegrationTests;

public class AiTriageIntegrationTests
{

    [Fact]
    public async Task New_ticket_gets_internal_ai_comment()
    {
        using var factory = new AiTriageWebAppFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var account = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var ticket = new Ticket { CustomerAccountId = account.Id, Number = 1, Title = "VPN not connecting", Description = "Fails with error 720" };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        // Seed a minimal enabled AI agent profile
        var aiUser = new ApplicationUser { UserName = "ai-bot@example.com", Email = "ai-bot@example.com", EmailConfirmed = true };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Tier1 Bot", IsEnabled = true });
        db.SaveChanges();

        // Act: run triage service directly (background worker covered indirectly)
        var triage = scope.ServiceProvider.GetRequiredService<IAiTriageService>();
        _ = await triage.ProcessAsync(1);

        // Assert
        var updated = db.Tickets.Include(t => t.Messages).First(t => t.Id == ticket.Id);
        updated.Messages.Should().NotBeEmpty();
        updated.Messages[0].AuthorType.Should().Be(MessageAuthorType.AI);
        updated.Messages[0].Visibility.Should().Be(MessageVisibility.Private);
        updated.Messages[0].Body.Should().Contain("AI action: comment");
        updated.Status.Should().Be(TicketStatus.New); // comment does not change status
    }

    [Fact]
    public async Task New_ticket_can_be_resolved_by_ai()
    {
        using var factory = new AiTriageWebAppFactory().WithFakeModelResponse("{ \n  \"action\": \"resolve\", \n  \"reason\": \"issue fixed via known KB\", \n  \"confidence\": 0.95 \n}");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var account = new CustomerAccount { Name = "Wayne Enterprises" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var ticket = new Ticket { CustomerAccountId = account.Id, Number = 2, Title = "Printer offline", Description = "Users cannot print" };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        var aiUser = new ApplicationUser { UserName = "ai-resolver@example.com", Email = "ai-resolver@example.com", EmailConfirmed = true };
        db.Users.Add(aiUser);
        db.SaveChanges();

        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = aiUser.Id, Name = "AI Resolver Bot", IsEnabled = true });
        db.SaveChanges();

        var triage = scope.ServiceProvider.GetRequiredService<IAiTriageService>();
        _ = await triage.ProcessAsync(1);

        var updated = db.Tickets.Include(t => t.Messages).First(t => t.Id == ticket.Id);
        updated.Status.Should().Be(TicketStatus.Resolved);
        updated.Messages.Should().NotBeEmpty();
        updated.Messages[0].Body.Should().Contain("AI action: resolve");
    }
}

// Minimal fake OpenAI client that returns deterministic content
internal sealed class FakeOpenAiClient(string content) : IOpenAiClient
{
    private readonly string _content = content;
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

public class AiTriageWebAppFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = $"./it-ai-triage-{Guid.NewGuid()}.db";
    private string _modelResponse = "{ \"action\": \"comment\", \"content\": \"Try restarting the VPN service.\", \"confidence\": 0.9 }";

    public AiTriageWebAppFactory WithFakeModelResponse(string content)
    {
        _modelResponse = content;
        return this;
    }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((ctx, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DisableStartupMigrations"] = "true",
                // Disable background worker to keep tests deterministic; we invoke IAiTriageService directly
                ["AI:Enabled"] = "false",
                ["AiTriage:Enabled"] = "true",
                ["AiTriage:IntervalSeconds"] = "1",
                ["AiTriage:MaxTicketsPerRun"] = "1"
            });
        });

        builder.ConfigureServices(services =>
        {
            // Replace DbContext with a unique per-test SQLite file DB
            var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
            if (descriptor is not null) services.Remove(descriptor);
            services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={_dbPath}"));

            // Replace OpenAI client with test fake
            var aiDesc = services.SingleOrDefault(d => d.ServiceType == typeof(IOpenAiClient));
            if (aiDesc is not null) services.Remove(aiDesc);
            services.AddSingleton<IOpenAiClient>(_ => new FakeOpenAiClient(_modelResponse));

            // Ensure database exists and migrations applied
            using var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.EnsureDeleted();
            db.Database.Migrate();
        });
    }
}
