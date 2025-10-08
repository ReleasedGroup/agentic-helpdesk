using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class NavigationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public NavigationTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Nav_contains_expected_labels_and_icons()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();

        // Renamed items should be present
        html.Should().Contain("New Ticket");
        html.Should().Contain("Knowledge Base");

        // Old labels should not be present
        html.Should().NotContain("Public: New Ticket");
        html.Should().NotContain("Public: Knowledge Base");

        // At least one icon class should render in markup
        html.Should().Contain("bi-house-door-fill-nav-menu");
    }

    [Fact]
    public async Task Header_contains_mobile_hamburger_button()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/");
        resp.EnsureSuccessStatusCode();
        var html = await resp.Content.ReadAsStringAsync();

        // Hamburger button for small screens should render in markup
        html.Should().Contain("aria-label=\"Open navigation\"");
        html.Should().Contain("bi-list-nested-nav-menu");
    }
}
