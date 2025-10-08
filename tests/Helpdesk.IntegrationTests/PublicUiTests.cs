using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class PublicUiTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public PublicUiTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task GET_public_ticket_returns_200_and_contains_title()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/public/ticket");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().Contain("Create a Ticket");
    }

    [Fact]
    public async Task GET_public_kb_returns_200_and_contains_title()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/public/kb");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().Contain("Knowledge Base");
    }

    [Fact]
    public async Task Public_KB_Shows_Published_Global_Articles()
    {
        using var client = _factory.CreateClient();

        // Create a published global article
        var createResp = await client.PostAsJsonAsync(
            "/api/kb/articles",
            new Helpdesk.Shared.Contracts.KnowledgeArticleCreateRequest(
                Title: "Public KB Visibility",
                Content: "This is a public KB test article.",
                Category: "Testing",
                Tags: "public,testing",
                Published: true,
                CustomerAccountId: null));
        createResp.EnsureSuccessStatusCode();

        // The public KB page should render the newly created article
        var page = await client.GetAsync("/public/kb");
        page.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await page.Content.ReadAsStringAsync();
        html.Should().Contain("Public KB Visibility");
    }

    [Fact]
    public async Task GET_login_returns_200_and_contains_sign_in()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/login");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().Contain("Sign in");
    }

    [Fact]
    public async Task Public_KB_DeepLink_By_CustomerAccountId_Shows_Articles()
    {
        using var client = _factory.CreateClient();

        // Create a customer account and an account-specific published article
        Guid accId;
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Helpdesk.Server.Data.ApplicationDbContext>();
            var acc = db.CustomerAccounts.Add(new Helpdesk.Server.Data.CustomerAccount { Name = "Contoso Ltd" }).Entity;
            await db.SaveChangesAsync();
            accId = acc.Id;
        }

        var createResp = await client.PostAsJsonAsync(
            "/api/kb/articles",
            new Helpdesk.Shared.Contracts.KnowledgeArticleCreateRequest(
                Title: "Contoso VPN Guide",
                Content: "VPN setup steps for Contoso",
                Category: "Networking",
                Tags: "vpn,network",
                Published: true,
                CustomerAccountId: accId));
        createResp.EnsureSuccessStatusCode();

        // Deep-link with customerAccountId so the public KB includes account-scoped articles
        var page = await client.GetAsync($"/public/kb?customerAccountId={accId}");
        page.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await page.Content.ReadAsStringAsync();
        html.Should().Contain("Contoso VPN Guide");
    }
}
