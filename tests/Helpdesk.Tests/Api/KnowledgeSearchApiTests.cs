using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class KnowledgeSearchApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public KnowledgeSearchApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Search_returns_snippets_and_urls()
    {
        using var client = _factory.CreateClient();

        Guid accId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = db.CustomerAccounts.FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Search Co" }).Entity;
            await db.SaveChangesAsync();
            accId = acc.Id;
        }

        // Create a published article with distinctive content and tags
        var body = "When VPN disconnects frequently, check logs and restart the VPN service on Windows.";
        var create = new KnowledgeArticleCreateRequest(
            Title: "VPN Disconnects",
            Content: body,
            Category: "Networking",
            Tags: "vpn,windows",
            Published: true,
            CustomerAccountId: accId);

        (await client.PostAsJsonAsync("/api/kb/articles", create)).EnsureSuccessStatusCode();

        // Search for keyword that exists in body
        var results = await client.GetFromJsonAsync<List<KnowledgeSearchResult>>($"/api/kb/search?customerAccountId={accId}&q=disconnects&max=3");
        results.Should().NotBeNull();
        results!.Count.Should().BeGreaterThan(0);

        var first = results[0];
        first.Snippet.Should().NotBeNullOrWhiteSpace();
        first.Url.Should().StartWith($"/public/kb/");
        first.Url.Should().Contain(accId.ToString()); // includes customerAccountId for scoped articles
        first.Score.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Search_respects_account_scope_and_published_flag()
    {
        using var client = _factory.CreateClient();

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

        // Global published
        (await client.PostAsJsonAsync("/api/kb/articles", new KnowledgeArticleCreateRequest(
            Title: "Reset MFA",
            Content: "Steps to reset mfa",
            Category: null,
            Tags: "security,azure",
            Published: true,
            CustomerAccountId: null))).EnsureSuccessStatusCode();

        // Account A draft and published
        (await client.PostAsJsonAsync("/api/kb/articles", new KnowledgeArticleCreateRequest(
            Title: "VPN Draft",
            Content: "Internal steps for VPN",
            Category: null,
            Tags: "vpn",
            Published: false,
            CustomerAccountId: accA))).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync("/api/kb/articles", new KnowledgeArticleCreateRequest(
            Title: "VPN Published",
            Content: "Public VPN help",
            Category: null,
            Tags: "vpn",
            Published: true,
            CustomerAccountId: accA))).EnsureSuccessStatusCode();

        // Search for VPN as Account B: should not see Account A scoped content
        var resB = await client.GetFromJsonAsync<List<KnowledgeSearchResult>>($"/api/kb/search?customerAccountId={accB}&q=vpn");
        resB!.Any(x => x.Title.Contains("VPN", StringComparison.OrdinalIgnoreCase)).Should().BeFalse();

        // Search for VPN as Account A, published only = true by default: should include published but not draft
        var resA = await client.GetFromJsonAsync<List<KnowledgeSearchResult>>($"/api/kb/search?customerAccountId={accA}&q=vpn");
        resA!.Any(x => x.Title.Contains("Draft", StringComparison.OrdinalIgnoreCase)).Should().BeFalse();
        resA!.Any(x => x.Title.Contains("Published", StringComparison.OrdinalIgnoreCase)).Should().BeTrue();
    }
}

