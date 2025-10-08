using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class AgentUiAntiforgeryFormTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AgentUiAntiforgeryFormTests(TestWebApplicationFactory factory) => _factory = factory;

    private static async Task AuthenticateAsAdminAsync(HttpClient client)
    {
        var form = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "Admin!12345"),
            new("rememberMe", "true"),
            new("returnUrl", "/")
        };
        var content = new FormUrlEncodedContent(form!);
        var resp = await client.PostAsync("/auth/login", content);
        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location!.ToString().Should().Be("/");
    }

    [Fact]
    public async Task AgentQueue_UsesButtonClick_NotFormSubmit()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        await AuthenticateAsAdminAsync(client);

        var resp = await client.GetAsync("/agent/queue");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();

        html.Should().Contain("Agent Queue");
        html.Should().Contain("type=\"button\">Load</button>");
        html.Should().NotContain("type=\"submit\">Load</button>");
    }

    [Fact]
    public async Task Notifications_UsesButtonClick_NotFormSubmit()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        await AuthenticateAsAdminAsync(client);

        var resp = await client.GetAsync("/agent/notifications");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();

        html.Should().Contain("Notifications");
        html.Should().Contain("type=\"button\">Load</button>");
        html.Should().NotContain("type=\"submit\">Load</button>");
    }
}
