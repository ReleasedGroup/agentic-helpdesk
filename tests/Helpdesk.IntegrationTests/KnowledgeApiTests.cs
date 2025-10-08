using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Shared.Contracts;

namespace Helpdesk.IntegrationTests;

public class KnowledgeApiTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public KnowledgeApiTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Create_and_query_articles_by_category()
    {
        using var client = _factory.CreateClient();

        // Create two global published articles in different categories
        var a1 = new KnowledgeArticleCreateRequest(
            Title: "Reset VPN",
            Content: "Steps to reset VPN.",
            Category: "Networking",
            Tags: "vpn,network",
            Published: true,
            CustomerAccountId: null);
        var a2 = new KnowledgeArticleCreateRequest(
            Title: "Reset Password",
            Content: "Steps to reset password.",
            Category: "Accounts",
            Tags: "password,account",
            Published: true,
            CustomerAccountId: null);

        var r1 = await client.PostAsJsonAsync("/api/kb/articles", a1);
        r1.StatusCode.Should().Be(HttpStatusCode.Created);
        var d1 = await r1.Content.ReadFromJsonAsync<KnowledgeArticleDto>();
        d1!.Category.Should().Be("Networking");

        var r2 = await client.PostAsJsonAsync("/api/kb/articles", a2);
        r2.StatusCode.Should().Be(HttpStatusCode.Created);

        // Query all published
        var listAll = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>("/api/kb/articles?publishedOnly=true");
        listAll!.Any(x => x.Title == "Reset VPN").Should().BeTrue();
        listAll!.Any(x => x.Title == "Reset Password").Should().BeTrue();

        // Query by category
        var listNet = await client.GetFromJsonAsync<List<KnowledgeArticleDto>>("/api/kb/articles?publishedOnly=true&category=Networking");
        listNet!.Should().ContainSingle(x => x.Title == "Reset VPN");
        listNet!.Any(x => x.Title == "Reset Password").Should().BeFalse();

        // Category filter works (no categories endpoint)
    }
}
