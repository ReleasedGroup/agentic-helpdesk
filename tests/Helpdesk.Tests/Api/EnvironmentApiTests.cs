using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class EnvironmentApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public EnvironmentApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Create_Item_With_Secrets_Link_To_Ticket_And_List()
    {
        using var client = _factory.CreateClient();

        // Seed account with domain mapping
        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = new CustomerAccount { Name = "Wayne Enterprises", ExternalRef = "wayne.com" };
            db.CustomerAccounts.Add(acc);
            db.SaveChanges();
            accountId = acc.Id;
        }

        // Create a ticket for the account (anonymous public endpoint)
        var tReq = new PublicTicketCreateRequest("bruce@wayne.com", "VPN Down", "Users cannot connect to VPN");
        var tResp = await client.PostAsJsonAsync("/api/public/tickets", tReq);
        tResp.EnsureSuccessStatusCode();
        var t = await tResp.Content.ReadFromJsonAsync<PublicTicketCreateResponse>();
        t.Should().NotBeNull();

        // Create environment item with secrets
        var envReq = new EnvironmentItemCreateRequest(
            CustomerAccountId: accountId,
            Name: "EdgeRouter-01",
            Kind: "NetworkDevice",
            Properties: "{\"ip\":\"10.0.0.1\"}",
            Secrets: new Dictionary<string, string> { ["adminPassword"] = "P@ssw0rd!", ["snmpCommunity"] = "private" });
        var envResp = await client.PostAsJsonAsync("/api/env/items", envReq);
        if (!envResp.IsSuccessStatusCode)
        {
            var body = await envResp.Content.ReadAsStringAsync();
            throw new Exception($"Create env item failed: {(int)envResp.StatusCode} {envResp.ReasonPhrase} - {body}");
        }
        var created = await envResp.Content.ReadFromJsonAsync<EnvironmentItemDto>();
        created.Should().NotBeNull();
        created!.Name.Should().Be("EdgeRouter-01");

        // Fetch item, ensure secret keys are returned but not values
        var envDetail = await client.GetFromJsonAsync<EnvironmentItemDto>($"/api/env/items/{created!.Id}?customerAccountId={accountId}");
        envDetail.Should().NotBeNull();
        envDetail!.SecretKeys.Should().BeEquivalentTo(new[] { "adminPassword", "snmpCommunity" });

        // Link env item to the ticket
        var linkReq = new TicketEnvironmentLinkRequest(accountId, created.Id);
        var linkResp = await client.PostAsJsonAsync($"/api/tickets/{t!.Id}/env-items", linkReq);
        linkResp.EnsureSuccessStatusCode();

        // List linked env items on ticket
        var listResp = await client.GetAsync($"/api/tickets/{t.Id}/env-items?customerAccountId={accountId}");
        if (!listResp.IsSuccessStatusCode)
        {
            var body = await listResp.Content.ReadAsStringAsync();
            throw new Exception($"List linked env items failed: {(int)listResp.StatusCode} {listResp.ReasonPhrase} - {body}");
        }
        var list = await listResp.Content.ReadFromJsonAsync<List<EnvironmentItemSummary>>();
        list.Should().NotBeNull();
        list!.Select(x => x.Name).Should().Contain("EdgeRouter-01");

        // Update a secret value
        var setSecretResp = await client.PostAsJsonAsync($"/api/env/items/{created.Id}/secrets?customerAccountId={accountId}", new EnvironmentSecretSetRequest("adminPassword", "N3wP@ss!"));
        setSecretResp.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Delete_Secret_And_Delete_Item_Cascades_Links()
    {
        using var client = _factory.CreateClient();

        // Seed account with domain mapping
        Guid accountId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = new CustomerAccount { Name = "Parker Industries", ExternalRef = "parker.com" };
            db.CustomerAccounts.Add(acc);
            db.SaveChanges();
            accountId = acc.Id;
        }

        // Create a ticket
        var tReq = new PublicTicketCreateRequest("peter@parker.com", "Printer offline", "Floor 3 printer is offline");
        var tResp = await client.PostAsJsonAsync("/api/public/tickets", tReq);
        tResp.EnsureSuccessStatusCode();
        var t = await tResp.Content.ReadFromJsonAsync<PublicTicketCreateResponse>();
        t.Should().NotBeNull();

        // Create environment item
        var envReq = new EnvironmentItemCreateRequest(
            CustomerAccountId: accountId,
            Name: "Printer-3F",
            Kind: "Printer",
            Properties: "{\"ip\":\"10.10.3.25\"}",
            Secrets: new Dictionary<string, string> { ["adminPin"] = "1234", ["snmpCommunity"] = "private" });
        var envResp = await client.PostAsJsonAsync("/api/env/items", envReq);
        envResp.EnsureSuccessStatusCode();
        var created = await envResp.Content.ReadFromJsonAsync<EnvironmentItemDto>();
        created.Should().NotBeNull();

        // Remove one secret
        var delSecret = await client.DeleteAsync($"/api/env/items/{created!.Id}/secrets/snmpCommunity?customerAccountId={accountId}");
        delSecret.EnsureSuccessStatusCode();

        // Verify keys list excludes deleted secret
        var envDetail = await client.GetFromJsonAsync<EnvironmentItemDto>($"/api/env/items/{created!.Id}?customerAccountId={accountId}");
        envDetail!.SecretKeys.Should().Contain("adminPin").And.NotContain("snmpCommunity");

        // Link env item to the ticket
        var linkReq = new TicketEnvironmentLinkRequest(accountId, created.Id);
        var linkResp = await client.PostAsJsonAsync($"/api/tickets/{t!.Id}/env-items", linkReq);
        linkResp.EnsureSuccessStatusCode();

        // Now delete the environment item
        var delResp = await client.DeleteAsync($"/api/env/items/{created.Id}?customerAccountId={accountId}");
        delResp.EnsureSuccessStatusCode();

        // Get should be 404
        var getAfter = await client.GetAsync($"/api/env/items/{created.Id}?customerAccountId={accountId}");
        getAfter.StatusCode.Should().Be(System.Net.HttpStatusCode.NotFound);

        // Linked items should be empty after cascade
        var listLinked = await client.GetFromJsonAsync<List<EnvironmentItemSummary>>($"/api/tickets/{t.Id}/env-items?customerAccountId={accountId}");
        listLinked.Should().NotBeNull();
        listLinked!.Should().BeEmpty();
    }

    [Fact]
    public async Task Linking_Is_Idempotent_And_Enforces_Tenant_Scope()
    {
        using var client = _factory.CreateClient();

        // Seed two accounts with domain mapping
        Guid accountA;
        Guid accountB;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = new CustomerAccount { Name = "Account A", ExternalRef = "a.test" };
            var b = new CustomerAccount { Name = "Account B", ExternalRef = "b.test" };
            db.CustomerAccounts.AddRange(a, b);
            db.SaveChanges();
            accountA = a.Id;
            accountB = b.Id;
        }

        // Create ticket for A
        var tResp = await client.PostAsJsonAsync("/api/public/tickets", new PublicTicketCreateRequest("alice@a.test", "WiFi issue", "Cannot connect"));
        tResp.EnsureSuccessStatusCode();
        var t = await tResp.Content.ReadFromJsonAsync<PublicTicketCreateResponse>();

        // Create env items for A and B
        var envA = await (await client.PostAsJsonAsync("/api/env/items", new EnvironmentItemCreateRequest(accountA, "AP-01", "AccessPoint"))).Content.ReadFromJsonAsync<EnvironmentItemDto>();
        var envB = await (await client.PostAsJsonAsync("/api/env/items", new EnvironmentItemCreateRequest(accountB, "Router-B", "Router"))).Content.ReadFromJsonAsync<EnvironmentItemDto>();

        // Attempt to link B's item to A's ticket should not succeed (NotFound due to account scoping on env lookup)
        var notFound = await client.PostAsJsonAsync($"/api/tickets/{t!.Id}/env-items", new TicketEnvironmentLinkRequest(accountA, envB!.Id));
        notFound.StatusCode.Should().Be(System.Net.HttpStatusCode.NotFound);

        // Link A's item twice should be idempotent (no duplicates)
        var ok1 = await client.PostAsJsonAsync($"/api/tickets/{t!.Id}/env-items", new TicketEnvironmentLinkRequest(accountA, envA!.Id));
        var ok2 = await client.PostAsJsonAsync($"/api/tickets/{t!.Id}/env-items", new TicketEnvironmentLinkRequest(accountA, envA!.Id));
        ok1.EnsureSuccessStatusCode();
        ok2.EnsureSuccessStatusCode();

        var list = await client.GetFromJsonAsync<List<EnvironmentItemSummary>>($"/api/tickets/{t.Id}/env-items?customerAccountId={accountA}");
        list.Should().NotBeNull();
        list!.Count(x => x.Id == envA.Id).Should().Be(1);
    }
}
