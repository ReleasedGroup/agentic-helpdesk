using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class TicketListFiltersTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public TicketListFiltersTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Filters_Priority_Unassigned_Assignee_Search_Pagination()
    {
        using var client = _factory.CreateClient();

        // Seed an account
        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = new CustomerAccount { Name = "Fabrikam" };
            db.CustomerAccounts.Add(acc);
            db.SaveChanges();
            accountId = acc.Id;
        }

        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();

        // Seed identity users for FK constraints when assigning tickets
        using (var scope2 = _factory.Services.CreateScope())
        {
            var db = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Users.Add(new ApplicationUser
            {
                Id = user1,
                UserName = $"agent-{user1}@example.com",
                NormalizedUserName = $"AGENT-{user1}@EXAMPLE.COM",
                Email = $"agent-{user1}@example.com",
                NormalizedEmail = $"AGENT-{user1}@EXAMPLE.COM",
                SecurityStamp = Guid.NewGuid().ToString("N")
            });
            db.Users.Add(new ApplicationUser
            {
                Id = user2,
                UserName = $"agent-{user2}@example.com",
                NormalizedUserName = $"AGENT-{user2}@EXAMPLE.COM",
                Email = $"agent-{user2}@example.com",
                NormalizedEmail = $"AGENT-{user2}@EXAMPLE.COM",
                SecurityStamp = Guid.NewGuid().ToString("N")
            });
            db.SaveChanges();
        }

        // Create tickets with variations
        // 1: Unassigned, Urgent, Title contains "Outage"
        var resp1 = await client.PostAsJsonAsync("/api/tickets",
            new TicketCreateRequest(accountId, "Email Outage", "All users affected", "Urgent", null));
        if (!resp1.IsSuccessStatusCode)
        {
            var body = await resp1.Content.ReadAsStringAsync();
            throw new Exception($"POST /api/tickets failed: {(int)resp1.StatusCode} {resp1.ReasonPhrase} Body: {body}");
        }
        // 2: Assigned to user1, Medium, Title contains "Printer"
        var resp2 = await client.PostAsJsonAsync("/api/tickets",
            new TicketCreateRequest(accountId, "Printer jam at 3F", "Tray 2", "Medium", user1));
        if (!resp2.IsSuccessStatusCode)
        {
            var body = await resp2.Content.ReadAsStringAsync();
            throw new Exception($"POST /api/tickets failed: {(int)resp2.StatusCode} {resp2.ReasonPhrase} Body: {body}");
        }
        // 3: Assigned to user2, High, Title contains "Laptop"
        var resp3 = await client.PostAsJsonAsync("/api/tickets",
            new TicketCreateRequest(accountId, "Laptop blue screen", "BSOD", "High", user2));
        if (!resp3.IsSuccessStatusCode)
        {
            var body = await resp3.Content.ReadAsStringAsync();
            throw new Exception($"POST /api/tickets failed: {(int)resp3.StatusCode} {resp3.ReasonPhrase} Body: {body}");
        }

        // Priority filter: Urgent
        var urgent = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&priority=Urgent");
        urgent.Should().NotBeNull();
        urgent!.Should().ContainSingle(x => x.Title.Contains("Email Outage"));

        // Unassigned queue
        var unassigned = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&unassigned=true");
        unassigned!.Should().ContainSingle(x => x.Title.Contains("Email Outage"));

        // Assignee filter: user1 (Mine scenario)
        var mine = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&assignee={user1}");
        mine!.Should().ContainSingle(x => x.Title.Contains("Printer"));

        // Search filter
        var searchLaptop = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&q=laptop");
        searchLaptop!.Should().ContainSingle(x => x.Title.Contains("Laptop"));

        // Pagination: create additional tickets and page through
        for (var i = 0; i < 12; i++)
        {
            await client.PostAsJsonAsync("/api/tickets",
                new TicketCreateRequest(accountId, $"Extra {i}", null, null, null));
        }

        var page1 = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&page=1&pageSize=5");
        page1!.Count.Should().Be(5);
        var page2 = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&page=2&pageSize=5");
        page2!.Count.Should().Be(5);
        var page3 = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&page=3&pageSize=5");
        page3!.Count.Should().BeGreaterThan(0);

        // Update statuses so some are closed/resolved, then verify openOnly filter
        // Close the first (Email Outage) and resolve another (Printer)
        var createdUrgent = urgent!.First(x => x.Title.Contains("Email Outage"));
        var createdPrinter = mine!.First(x => x.Title.Contains("Printer"));
        var closeResp = await client.PutAsJsonAsync($"/api/tickets/{createdUrgent.Id}", new TicketUpdateRequest(accountId, Status: "Closed"));
        closeResp.EnsureSuccessStatusCode();
        var resolveResp = await client.PutAsJsonAsync($"/api/tickets/{createdPrinter.Id}", new TicketUpdateRequest(accountId, Status: "Resolved"));
        resolveResp.EnsureSuccessStatusCode();

        var openOnlyList = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}&openOnly=true");
        openOnlyList.Should().NotBeNull();
        openOnlyList!.Any(x => x.Id == createdUrgent.Id).Should().BeFalse();
        openOnlyList!.Any(x => x.Id == createdPrinter.Id).Should().BeFalse();
    }
}
