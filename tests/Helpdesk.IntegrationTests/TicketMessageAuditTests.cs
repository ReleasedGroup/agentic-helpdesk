using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Extensions.DependencyInjection;
using Helpdesk.Shared.Contracts;

namespace Helpdesk.IntegrationTests;

public class TicketMessageAuditTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public TicketMessageAuditTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Posting_message_emits_audit_and_persists_visibility_and_author()
    {
        using var client = _factory.CreateClient();

        // Reset audit capture
        TestAuditLogger.Reset();

        Guid accountId;
        // Seed an account and ticket
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = new CustomerAccount { Name = "Wayne Enterprises" };
            db.CustomerAccounts.Add(acc);
            db.SaveChanges();
            accountId = acc.Id;

            var t = new Ticket { CustomerAccountId = accountId, Number = 1, Title = "Test" };
            db.Tickets.Add(t);
            db.SaveChanges();
        }

        // Get the created ticket id
        Guid ticketId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            ticketId = db.Tickets.Select(t => t.Id).First();
        }

        // Post a private AI message
        var add = new AddMessageRequest(accountId, "AI note", "Private", "AI");
        var resp = await client.PostAsJsonAsync($"/api/tickets/{ticketId}/messages", add);
        resp.EnsureSuccessStatusCode();

        // Verify audit captured
        TestAuditLogger.Actions.Should().Contain("ticket.message.add");

        // Verify detail reflects message author and visibility
        var detail = await client.GetFromJsonAsync<TicketDetail>($"/api/tickets/{ticketId}?customerAccountId={accountId}");
        detail.Should().NotBeNull();
        detail!.Messages.Should().NotBeEmpty();
        var last = detail.Messages.Last();
        last.AuthorType.Should().Be("AI");
        last.Visibility.Should().Be("Private");
    }
}
