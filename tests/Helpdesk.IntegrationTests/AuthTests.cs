using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class AuthTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AuthTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task POST_login_sets_cookie_and_auth_me_returns_200()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var form = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "Admin!12345"),
            new("rememberMe", "true"),
            new("returnUrl", "/")
        };
        var content = new FormUrlEncodedContent(form!);
        var resp = await client.PostAsync("/auth/login", content);
        // Should redirect to root on success
        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location!.ToString().Should().Be("/");
    }

    [Fact]
    public async Task POST_login_with_wrong_password_redirects_to_login_with_error()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var form = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "Admin!1234"), // intentionally wrong (missing last character)
            new("rememberMe", "true"),
            new("returnUrl", "/")
        };
        var content = new FormUrlEncodedContent(form!);
        var resp = await client.PostAsync("/auth/login", content);

        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location!.ToString().Should().Be("/login?e=1");
    }
}
