using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Security;

public class RateLimitingTests : IClassFixture<Api.CustomWebApplicationFactory>
{
    private readonly Api.CustomWebApplicationFactory _factory;
    public RateLimitingTests(Api.CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Public_Ticket_Creation_Is_Rate_Limited()
    {
        using var client = _factory.CreateClient();

        // Seed an account with domain mapping
        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (!db.CustomerAccounts.Any())
            {
                db.CustomerAccounts.Add(new CustomerAccount { Name = "Acme", ExternalRef = "acme.com" });
                db.SaveChanges();
            }
            accountId = db.CustomerAccounts.Select(a => a.Id).First();
        }

        var req = new PublicTicketCreateRequest("user@acme.com", "Rate limit probe", "Body");
        HttpStatusCode? lastStatus = null;
        var tooManySeen = false;
        for (var i = 0; i < 10; i++)
        {
            var resp = await client.PostAsJsonAsync("/api/public/tickets", req);
            lastStatus = resp.StatusCode;
            if (resp.StatusCode == HttpStatusCode.TooManyRequests)
            {
                tooManySeen = true;
                break;
            }
        }

        tooManySeen.Should().BeTrue("exceeding the configured token bucket should trigger 429");
    }
}
