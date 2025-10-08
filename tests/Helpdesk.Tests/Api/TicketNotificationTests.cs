using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class TicketNotificationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public TicketNotificationTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Assigning_Ticket_Creates_DB_Notification()
    {
        using var client = _factory.CreateClient();

        // Seed an account
        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = new CustomerAccount { Name = "Wayne Corp" };
            db.CustomerAccounts.Add(acc);
            db.SaveChanges();
            accountId = acc.Id;
        }

        // Create ticket
        var createReq = new TicketCreateRequest(accountId, "Network outage", "", null, null);
        var createResp = await client.PostAsJsonAsync("/api/tickets", createReq);
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<TicketCreateResponse>();
        created.Should().NotBeNull();

        // Assign ticket to a user (must exist due to FK)
        var userId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Users.Add(new ApplicationUser { Id = userId, UserName = $"user-{userId}" });
            db.SaveChanges();
        }
        var updateReq = new TicketUpdateRequest(accountId, AssignedToUserId: userId);
        var updateResp = await client.PutAsJsonAsync($"/api/tickets/{created!.Id}", updateReq);
        updateResp.EnsureSuccessStatusCode();

        // Verify Notification row created
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifs = db.Notifications.Where(n => n.RecipientUserId == userId).ToList();
            notifs.Should().NotBeEmpty();
            notifs.Any(n => n.Kind == "ticket.assigned").Should().BeTrue();
        }
    }
}
