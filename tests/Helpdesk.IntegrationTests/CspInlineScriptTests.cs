using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class CspInlineScriptTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public CspInlineScriptTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_page_contains_no_importmap_inline_script()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/login");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().NotContain("type=\"importmap\"");
    }
}

