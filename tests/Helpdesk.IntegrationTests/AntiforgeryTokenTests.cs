using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class AntiforgeryTokenTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AntiforgeryTokenTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task GET_antiforgery_token_returns_token_and_sets_cookie()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var resp = await client.GetAsync("/antiforgery/token");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await resp.Content.ReadAsStringAsync();
        var json = JsonNode.Parse(body)!.AsObject();
        json["token"]!.GetValue<string>().Should().NotBeNullOrWhiteSpace();

        // Cookie header should be present to establish antiforgery cookie
        resp.Headers.TryGetValues("Set-Cookie", out var cookies).Should().BeTrue();
    }
}

