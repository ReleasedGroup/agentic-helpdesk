using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class SettingsAuditTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public SettingsAuditTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Settings_set_and_delete_are_audited()
    {
        TestAuditLogger.Reset();
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Authenticate as admin to perform settings operations
        var loginForm = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "Admin!12345"),
            new("rememberMe", "true")
        };
        var loginResp = await client.PostAsync("/auth/login", new FormUrlEncodedContent(loginForm!));
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var key = $"TestKey_{Guid.NewGuid():N}";
        var setResp = await client.PostAsJsonAsync("/api/settings", new { Key = key, Value = "abc" });
        setResp.StatusCode.Should().Be(HttpStatusCode.NoContent);
        TestAuditLogger.Actions.Should().Contain("settings.set");

        var delResp = await client.DeleteAsync($"/api/settings/{key}");
        delResp.StatusCode.Should().Be(HttpStatusCode.NoContent);
        TestAuditLogger.Actions.Should().Contain("settings.delete");
    }
}

