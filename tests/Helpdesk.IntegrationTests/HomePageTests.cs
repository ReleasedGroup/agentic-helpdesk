using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class HomePageTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public HomePageTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task GET_root_returns_200_and_contains_hero_text()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().Contain("Multi-tenant IT Helpdesk");
        html.Should().Contain("AI Helpdesk for MSPs");
    }

    [Fact]
    public async Task GET_root_has_no_legacy_template_scripts()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();

        html.Should().NotContain("functions.js");
        html.Should().NotContain("gethtml.js");

        // Expected scripts only: our app bootstrap and Blazor
        html.Should().Contain("app.js");
        html.Should().Contain("_framework/blazor.web.js");
    }
}
