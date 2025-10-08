using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class AgentUiSmokeTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AgentUiSmokeTests(TestWebApplicationFactory factory) => _factory = factory;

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
    public async Task GET_agent_queue_renders_successfully()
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
        html.Should().Contain("User (for \"Mine\")");
    }

    [Fact]
    public async Task GET_agent_kb_renders_successfully()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        await AuthenticateAsAdminAsync(client);

        var resp = await client.GetAsync("/agent/kb");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().Contain("Knowledge Base");
        html.Should().Contain("Category");
    }

    [Fact]
    public async Task GET_agent_notifications_renders_successfully()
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
    }

    [Fact]
    public async Task GET_admin_settings_renders_successfully()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        await AuthenticateAsAdminAsync(client);

        var resp = await client.GetAsync("/admin/settings");
        var html = await resp.Content.ReadAsStringAsync();
        if (resp.StatusCode != HttpStatusCode.OK)
        {
            // Emit body for diagnostics
            Console.WriteLine(html);
        }
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("Settings");
    }
}
