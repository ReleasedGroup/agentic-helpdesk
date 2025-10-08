using System.Net;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class AuthAuditTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AuthAuditTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_success_and_failure_are_audited()
    {
        TestAuditLogger.Reset();

        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Failure first
        var badForm = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "wrong"),
            new("rememberMe", "false"),
            new("returnUrl", "/")
        };
        var badResp = await client.PostAsync("/auth/login", new FormUrlEncodedContent(badForm!));
        badResp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        TestAuditLogger.Actions.Should().Contain("auth.login.failure");

        // Success
        var goodForm = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "Admin!12345"),
            new("rememberMe", "true"),
            new("returnUrl", "/")
        };
        var okResp = await client.PostAsync("/auth/login", new FormUrlEncodedContent(goodForm!));
        okResp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        TestAuditLogger.Actions.Should().Contain("auth.login.success");

        // Logout
        var logoutResp = await client.PostAsync("/auth/logout", new StringContent(""));
        logoutResp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        TestAuditLogger.Actions.Should().Contain("auth.logout");
    }
}
