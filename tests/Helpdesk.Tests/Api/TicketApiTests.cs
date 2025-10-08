using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;

namespace Helpdesk.Tests.Api;

public class TicketApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public TicketApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Public_Create_Then_Get_List_Detail()
    {
        using var client = _factory.CreateClient();

        // Seed an account with domain mapping
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (!db.CustomerAccounts.Any())
            {
                var acc = new CustomerAccount { Name = "Acme", ExternalRef = "acme.com" };
                db.CustomerAccounts.Add(acc);
                db.SaveChanges();
                db.CustomerDomains.Add(new CustomerDomain { CustomerAccountId = acc.Id, Domain = "acme.com" });
                db.SaveChanges();
            }
        }

        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            accountId = db.CustomerAccounts.Select(a => a.Id).First();
        }

        // Create ticket using email (domain resolves to account)
        var createReq = new PublicTicketCreateRequest("user@acme.com", "Laptop issue", "Blue screen after login");
        var createResp = await client.PostAsJsonAsync("/api/public/tickets", createReq);
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<PublicTicketCreateResponse>();
        created.Should().NotBeNull();
        created!.Number.Should().Be(1);

        // List tickets for the account
        var list = await client.GetFromJsonAsync<List<TicketListItem>>($"/api/tickets?customerAccountId={accountId}");
        list.Should().NotBeNull();
        list!.Count.Should().Be(1);
        list[0].Status.Should().Be("New");
        list[0].Priority.Should().Be("Medium");

        // Get detail
        var detail = await client.GetFromJsonAsync<TicketDetail>($"/api/tickets/{created.Id}?customerAccountId={accountId}");
        detail.Should().NotBeNull();
        detail!.Messages.Should().NotBeEmpty();
        detail.Status.Should().Be("New");
        detail.Priority.Should().Be("Medium");

        // Add an internal message
        var addMsg = new AddMessageRequest(accountId, "Investigating", "Private", "Agent");
        var addResp = await client.PostAsJsonAsync($"/api/tickets/{created.Id}/messages", addMsg);
        addResp.EnsureSuccessStatusCode();

        var detail2 = await client.GetFromJsonAsync<TicketDetail>($"/api/tickets/{created.Id}?customerAccountId={accountId}");
        detail2!.Messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task Agent_Create_Then_Update_Ticket()
    {
        using var client = _factory.CreateClient();

        // Seed an account
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (!db.CustomerAccounts.Any())
            {
                db.CustomerAccounts.Add(new CustomerAccount { Name = "Contoso" });
                db.SaveChanges();
            }
        }

        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            accountId = db.CustomerAccounts.Select(a => a.Id).First();
        }

        var createReq = new TicketCreateRequest(accountId, "Printer jam", "Paper jam in tray 2", "High", null);
        var createResp = await client.PostAsJsonAsync("/api/tickets", createReq);
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<TicketCreateResponse>();
        created.Should().NotBeNull();
        created!.Priority.Should().Be("High");
        created.Status.Should().Be("New");

        // Update status and priority
        var updateReq = new TicketUpdateRequest(accountId, Status: "Open", Priority: "Urgent");
        var updateResp = await client.PutAsJsonAsync($"/api/tickets/{created.Id}", updateReq);
        updateResp.EnsureSuccessStatusCode();

        var detail = await client.GetFromJsonAsync<TicketDetail>($"/api/tickets/{created.Id}?customerAccountId={accountId}");
        detail.Should().NotBeNull();
        detail!.Status.Should().Be("Open");
        detail.Priority.Should().Be("Urgent");
    }

    [Fact]
    public async Task Ticket_Detail_Includes_AssignedToUserId()
    {
        using var client = _factory.CreateClient();

        // Seed an account
        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = new CustomerAccount { Name = "Stark Industries" };
            db.CustomerAccounts.Add(acc);
            db.SaveChanges();
            accountId = acc.Id;
        }

        // Create ticket
        var createReq = new TicketCreateRequest(accountId, "Email not syncing", "", null, null);
        var createResp = await client.PostAsJsonAsync("/api/tickets", createReq);
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<TicketCreateResponse>();
        created.Should().NotBeNull();

        // Get detail and verify assignment field present (null by default)
        var detail = await client.GetFromJsonAsync<TicketDetail>($"/api/tickets/{created!.Id}?customerAccountId={accountId}");
        detail.Should().NotBeNull();
        detail!.AssignedToUserId.Should().BeNull();
    }

    [Fact]
    public async Task Public_Create_Auto_Creates_Account_From_Email_Domain()
    {
        using var client = _factory.CreateClient();

        var resp = await client.PostAsJsonAsync("/api/public/tickets", new PublicTicketCreateRequest("someone@newco.test", "Test", "Body"));
        resp.EnsureSuccessStatusCode();
        var created = await resp.Content.ReadFromJsonAsync<PublicTicketCreateResponse>();

        // Verify account was created with domain mapping
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = await db.CustomerAccounts.FirstOrDefaultAsync(a => a.ExternalRef == "newco.test");
            acc.Should().NotBeNull();
            // Ensure domain record exists
            var dom = await db.CustomerDomains.FirstOrDefaultAsync(d => d.CustomerAccountId == acc!.Id && d.Domain == "newco.test");
            dom.Should().NotBeNull();
            created!.CustomerAccountId.Should().Be(acc!.Id);
        }
    }
}

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = $"./test-helpdesk-{Guid.NewGuid()}.db";
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        // Ensure our connection string and test-only flags are visible to the app configuration
        builder.ConfigureAppConfiguration((ctx, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DisableStartupMigrations"] = "true"
            });
        });

        builder.ConfigureServices(services =>
        {
            // Replace the ApplicationDbContext to force using our test database path
            var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
            if (descriptor is not null) services.Remove(descriptor);
            services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={_dbPath}"));

            // Apply migrations on first run
            using var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.EnsureDeleted();
            db.Database.Migrate();
        });
    }
}
