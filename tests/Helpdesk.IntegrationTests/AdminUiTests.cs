using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class AdminUiTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AdminUiTests(TestWebApplicationFactory factory) => _factory = factory;

    private static async Task AuthenticateAsAdminAsync(HttpClient client)
    {
        // Use known seeded admin from TestWebApplicationFactory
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
    public async Task GET_agent_environment_renders_successfully()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        await AuthenticateAsAdminAsync(client);

        var resp = await client.GetAsync("/agent/env");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await resp.Content.ReadAsStringAsync();
        html.Should().Contain("Environment Items");
    }
}
