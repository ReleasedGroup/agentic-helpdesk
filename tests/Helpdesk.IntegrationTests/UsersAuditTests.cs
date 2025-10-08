using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace Helpdesk.IntegrationTests;

public class UsersAuditTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public UsersAuditTests(TestWebApplicationFactory factory) => _factory = factory;

    public record InviteResponse(Guid Id, string Email, string[] Roles, string TemporaryPassword);

    [Fact]
    public async Task User_invite_and_role_update_are_audited()
    {
        TestAuditLogger.Reset();
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Authenticate as admin
        var loginForm = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "Admin!12345")
        };
        var loginResp = await client.PostAsync("/auth/login", new FormUrlEncodedContent(loginForm!));
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var email = $"user_{Guid.NewGuid():N}@example.com";
        var inviteResp = await client.PostAsJsonAsync("/api/users/invite", new { Email = email, Roles = new[] { "Agent" } });
        inviteResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var invite = await inviteResp.Content.ReadFromJsonAsync<InviteResponse>();
        invite.Should().NotBeNull();
        TestAuditLogger.Actions.Should().Contain("user.invite");

        // Update roles: add Admin
        var rolesResp = await client.PostAsJsonAsync($"/api/users/{invite!.Id}/roles", new { Roles = new[] { "Admin" } });
        rolesResp.StatusCode.Should().Be(HttpStatusCode.OK);
        TestAuditLogger.Actions.Should().Contain("user.roles.update");
    }

    [Fact]
    public async Task User_password_reset_is_audited()
    {
        TestAuditLogger.Reset();
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Authenticate as admin
        var loginForm = new List<KeyValuePair<string?, string?>>
        {
            new("email", "admin@example.com"),
            new("password", "Admin!12345")
        };
        var loginResp = await client.PostAsync("/auth/login", new FormUrlEncodedContent(loginForm!));
        loginResp.StatusCode.Should().Be(HttpStatusCode.Redirect);

        var email = $"user_{Guid.NewGuid():N}@example.com";
        var inviteResp = await client.PostAsJsonAsync("/api/users/invite", new { Email = email, Roles = Array.Empty<string>() });
        inviteResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var invite = await inviteResp.Content.ReadFromJsonAsync<InviteResponse>();

        var resetResp = await client.PostAsJsonAsync($"/api/users/{invite!.Id}/password", new { NewPassword = (string?)null });
        resetResp.StatusCode.Should().Be(HttpStatusCode.OK);

        TestAuditLogger.Actions.Should().Contain("user.password.reset");
    }
}
