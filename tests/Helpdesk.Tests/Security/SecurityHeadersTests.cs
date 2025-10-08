using System.Net;
using FluentAssertions;

namespace Helpdesk.Tests.Security;

public class SecurityHeadersTests : IClassFixture<Api.CustomWebApplicationFactory>
{
    private readonly Api.CustomWebApplicationFactory _factory;
    public SecurityHeadersTests(Api.CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Adds_Core_Security_Headers()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var headers = resp.Headers;
        headers.Contains("X-Content-Type-Options").Should().BeTrue();
        headers.Contains("X-Frame-Options").Should().BeTrue();
        headers.Contains("Referrer-Policy").Should().BeTrue();
        headers.Contains("Content-Security-Policy").Should().BeTrue();

        var csp = string.Join(" ", headers.GetValues("Content-Security-Policy"));
        csp.Should().Contain("script-src 'self'");
        csp.Should().Contain("style-src 'self' 'unsafe-inline'");
        csp.Should().Contain("connect-src 'self' ws: wss:");
        csp.Should().NotContain("unsafe-eval");
    }
}
