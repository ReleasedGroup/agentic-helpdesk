using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class KnowledgeApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public KnowledgeApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Create_List_Search_Update_Delete_KB()
    {
        using var client = _factory.CreateClient();

        // Seed two accounts
        Guid accA;
        Guid accB;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = db.CustomerAccounts.FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Acme" }).Entity;
            var b = db.CustomerAccounts.Skip(1).FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Umbrella" }).Entity;
            await db.SaveChangesAsync();
            accA = a.Id;
            accB = b.Id;
        }

        // Create a global article and an account-specific article
        var globalReq = new KnowledgeArticleCreateRequest("Reset MFA", "Steps to reset MFA", null, "security,azure", true, null);
        var aResp = await client.PostAsJsonAsync("/api/kb/articles", globalReq);
        aResp.EnsureSuccessStatusCode();
        var global = await aResp.Content.ReadFromJsonAsync<KnowledgeArticleDto>();
        global.Should().NotBeNull();

        var acctReq = new KnowledgeArticleCreateRequest("VPN Troubleshooting", "Check logs and restart service", null, "network,vpn", true, accA);
        var bResp = await client.PostAsJsonAsync("/api/kb/articles", acctReq);
        bResp.EnsureSuccessStatusCode();
        var acct = await bResp.Content.ReadFromJsonAsync<KnowledgeArticleDto>();
        acct.Should().NotBeNull();
        acct!.CustomerAccountId.Should().Be(accA);

        // List for Account A should include both global and account-specific
        var listA = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>($"/api/kb/articles?customerAccountId={accA}");
        listA.Should().NotBeNull();
        listA!.Count.Should().BeGreaterOrEqualTo(2);

        // List for Account B should include global but not Account A specific
        var listB = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>($"/api/kb/articles?customerAccountId={accB}");
        listB.Should().NotBeNull();
        listB!.Any(x => x.Id == acct!.Id).Should().BeFalse();
        listB!.Any(x => x.Id == global!.Id).Should().BeTrue();

        // Search by query and tag
        var search = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>($"/api/kb/articles?customerAccountId={accA}&q=MFA&tags=azure");
        search.Should().NotBeNull();
        search!.Any(x => x.Id == global!.Id).Should().BeTrue();

        // Get one
        var one = await client.GetFromJsonAsync<KnowledgeArticleDto>($"/api/kb/articles/{acct!.Id}?customerAccountId={accA}");
        one.Should().NotBeNull();
        one!.Title.Should().Contain("VPN");

        // Update it
        var updReq = new KnowledgeArticleUpdateRequest(Title: "VPN Troubleshooting Guide", Published: true, CustomerAccountId: accA);
        var updResp = await client.PutAsJsonAsync($"/api/kb/articles/{acct!.Id}", updReq);
        updResp.EnsureSuccessStatusCode();
        var updated = await updResp.Content.ReadFromJsonAsync<KnowledgeArticleDto>();
        updated!.Title.Should().Be("VPN Troubleshooting Guide");

        // Delete it (must pass correct account to satisfy scope)
        var delResp = await client.DeleteAsync($"/api/kb/articles/{acct!.Id}?customerAccountId={accA}");
        delResp.StatusCode.Should().Be(System.Net.HttpStatusCode.NoContent);

        // Ensure it's gone
        var listAfter = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>($"/api/kb/articles?customerAccountId={accA}");
        listAfter!.Any(x => x.Id == acct.Id).Should().BeFalse();
    }

    [Fact]
    public async Task List_Without_AccountId_Returns_Global_Only()
    {
        using var client = _factory.CreateClient();

        Guid acc;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = db.CustomerAccounts.FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Wayne Enterprises" }).Entity;
            await db.SaveChangesAsync();
            acc = a.Id;
        }

        // Create global and account-specific
        var globalReq = new KnowledgeArticleCreateRequest("Password Policy", "Always use strong passwords", null, "security", true, null);
        var aResp = await client.PostAsJsonAsync("/api/kb/articles", globalReq);
        aResp.EnsureSuccessStatusCode();

        var acctReq = new KnowledgeArticleCreateRequest("VPN Setup", "Steps for VPN setup", null, "vpn,network", true, acc);
        var bResp = await client.PostAsJsonAsync("/api/kb/articles", acctReq);
        bResp.EnsureSuccessStatusCode();

        // Query without customerAccountId should return only global articles
        var list = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>("/api/kb/articles");
        list.Should().NotBeNull();
        list!.All(a => a.CustomerAccountId == null).Should().BeTrue();
    }

    [Fact]
    public async Task Search_Is_Case_Insensitive()
    {
        using var client = _factory.CreateClient();

        Guid acc;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = db.CustomerAccounts.FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Wayne Enterprises" }).Entity;
            await db.SaveChangesAsync();
            acc = a.Id;
        }

        // Create a global article with mixed case text
        var globalReq = new KnowledgeArticleCreateRequest("Reset MFA", "Steps to reset MFA for a user", null, "security,azure", true, null);
        var aResp = await client.PostAsJsonAsync("/api/kb/articles", globalReq);
        aResp.EnsureSuccessStatusCode();
        var global = await aResp.Content.ReadFromJsonAsync<KnowledgeArticleDto>();

        // Lowercase search should still match
        var results = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>($"/api/kb/articles?customerAccountId={acc}&q=mfa");
        results.Should().NotBeNull();
        results!.Any(x => x.Id == global!.Id).Should().BeTrue();
    }

    [Fact]
    public async Task PublishedOnly_Filters_Unpublished()
    {
        using var client = _factory.CreateClient();

        Guid acc;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = db.CustomerAccounts.FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Stark Industries" }).Entity;
            await db.SaveChangesAsync();
            acc = a.Id;
        }

        // Create one published and one draft article
        var draftReq = new KnowledgeArticleCreateRequest("Internal SOP", "Draft only", null, null, false, acc);
        var pubReq = new KnowledgeArticleCreateRequest("VPN Help", "Public instructions", null, null, true, acc);

        (await client.PostAsJsonAsync("/api/kb/articles", draftReq)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/kb/articles", pubReq)).EnsureSuccessStatusCode();

        var all = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>($"/api/kb/articles?customerAccountId={acc}");
        all.Should().NotBeNull();
        all!.Count(x => x.CustomerAccountId == acc).Should().BeGreaterOrEqualTo(2);

        var onlyPub = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>($"/api/kb/articles?customerAccountId={acc}&publishedOnly=true");
        onlyPub.Should().NotBeNull();
        onlyPub!.Any(x => x.CustomerAccountId == acc && x.Published == false).Should().BeFalse();
        onlyPub!.Any(x => x.CustomerAccountId == acc && x.Published == true).Should().BeTrue();
    }
}
