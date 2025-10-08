using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class TailwindLayoutTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public TailwindLayoutTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Root_does_not_reference_bootstrap_and_includes_app_css()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().NotContain("/lib/bootstrap/");
        html.Should().NotContain("bootstrap.min.css");
        html.Should().Contain("app.");
    }
}
