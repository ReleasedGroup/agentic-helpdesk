using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Auth;
using Helpdesk.Shared.Contracts;

namespace Helpdesk.Tests.Api;

public class UsersApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public UsersApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Lists_Users_After_Invite()
    {
        using var client = _factory.CreateClient();
        var email = $"listcheck-{Guid.NewGuid():N}@example.com";
        var invite = await client.PostAsJsonAsync("/api/users/invite", new UserInviteRequest(email, Array.Empty<string>()));
        invite.EnsureSuccessStatusCode();
        var list = await client.GetFromJsonAsync<List<UserSummary>>("/api/users");
        list.Should().NotBeNull();
        list!.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)).Should().BeTrue();
    }

    [Fact]
    public async Task Invites_User_And_Assigns_Roles()
    {
        using var client = _factory.CreateClient();
        var email = $"agent-{Guid.NewGuid():N}@example.com";
        var req = new UserInviteRequest(email, new[] { AppRoles.Agent });
        var resp = await client.PostAsJsonAsync("/api/users/invite", req);
        resp.EnsureSuccessStatusCode();
        var invited = await resp.Content.ReadFromJsonAsync<UserInviteResponse>();
        invited.Should().NotBeNull();
        invited!.Email.Should().Be(email);
        invited.Roles.Should().Contain(AppRoles.Agent);
        invited.TemporaryPassword.Should().NotBeNullOrWhiteSpace();

        // Verify appears in list with role
        var list = await client.GetFromJsonAsync<List<UserSummary>>("/api/users");
        list!.Any(u => u.Email == email && u.Roles.Contains(AppRoles.Agent)).Should().BeTrue();
    }

    [Fact]
    public async Task Updates_User_Roles()
    {
        using var client = _factory.CreateClient();
        // Create user first
        var email = $"user-{Guid.NewGuid():N}@example.com";
        var invite = await client.PostAsJsonAsync("/api/users/invite", new UserInviteRequest(email, Array.Empty<string>()));
        invite.EnsureSuccessStatusCode();
        var inv = await invite.Content.ReadFromJsonAsync<UserInviteResponse>();

        // Add Admin role
        var upd = await client.PostAsJsonAsync($"/api/users/{inv!.Id}/roles", new UserRolesUpdateRequest([AppRoles.Admin]));
        upd.EnsureSuccessStatusCode();
        var updated = await upd.Content.ReadFromJsonAsync<UserSummary>();
        updated!.Roles.Should().Contain(AppRoles.Admin);

        // Remove Admin, add Agent
        var upd2 = await client.PostAsJsonAsync($"/api/users/{inv!.Id}/roles", new UserRolesUpdateRequest([AppRoles.Agent]));
        upd2.EnsureSuccessStatusCode();
        var updated2 = await upd2.Content.ReadFromJsonAsync<UserSummary>();
        updated2!.Roles.Should().Contain(AppRoles.Agent);
        updated2.Roles.Should().NotContain(AppRoles.Admin);
    }

    [Fact]
    public async Task Filters_Users_By_Query()
    {
        using var client = _factory.CreateClient();
        var email1 = $"alice-{Guid.NewGuid():N}@example.com";
        var email2 = $"bob-{Guid.NewGuid():N}@example.com";

        // Invite two users
        (await client.PostAsJsonAsync("/api/users/invite", new UserInviteRequest(email1, Array.Empty<string>()))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/users/invite", new UserInviteRequest(email2, Array.Empty<string>()))).EnsureSuccessStatusCode();

        // Search by partial email
        var listAlice = await client.GetFromJsonAsync<List<UserSummary>>($"/api/users?q=alice-");
        listAlice.Should().NotBeNull();
        listAlice!.Any(u => string.Equals(u.Email, email1, StringComparison.OrdinalIgnoreCase)).Should().BeTrue();
        listAlice!.Any(u => string.Equals(u.Email, email2, StringComparison.OrdinalIgnoreCase)).Should().BeFalse();

        var listBob = await client.GetFromJsonAsync<List<UserSummary>>($"/api/users?q=bob-");
        listBob.Should().NotBeNull();
        listBob!.Any(u => string.Equals(u.Email, email2, StringComparison.OrdinalIgnoreCase)).Should().BeTrue();
        listBob!.Any(u => string.Equals(u.Email, email1, StringComparison.OrdinalIgnoreCase)).Should().BeFalse();
    }

    [Fact]
    public async Task Resets_Password_Generates_When_Empty()
    {
        using var client = _factory.CreateClient();
        var email = $"resetgen-{Guid.NewGuid():N}@example.com";
        var inviteResp = await client.PostAsJsonAsync("/api/users/invite", new UserInviteRequest(email, Array.Empty<string>()));
        inviteResp.EnsureSuccessStatusCode();
        var invited = await inviteResp.Content.ReadFromJsonAsync<UserInviteResponse>();

        var resetResp = await client.PostAsJsonAsync($"/api/users/{invited!.Id}/password", new UserPasswordResetRequest(null));
        resetResp.EnsureSuccessStatusCode();
        var body = await resetResp.Content.ReadFromJsonAsync<UserPasswordResetResponse>();
        body.Should().NotBeNull();
        body!.Password.Should().NotBeNullOrWhiteSpace();
        body.Generated.Should().BeTrue();
    }

    [Fact]
    public async Task Resets_Password_To_Provided_Value()
    {
        using var client = _factory.CreateClient();
        var email = $"resetset-{Guid.NewGuid():N}@example.com";
        var inviteResp = await client.PostAsJsonAsync("/api/users/invite", new UserInviteRequest(email, Array.Empty<string>()));
        inviteResp.EnsureSuccessStatusCode();
        var invited = await inviteResp.Content.ReadFromJsonAsync<UserInviteResponse>();

        var newPwd = $"New!{Guid.NewGuid():N}";
        var resetResp = await client.PostAsJsonAsync($"/api/users/{invited!.Id}/password", new UserPasswordResetRequest(newPwd));
        resetResp.EnsureSuccessStatusCode();
        var body = await resetResp.Content.ReadFromJsonAsync<UserPasswordResetResponse>();
        body.Should().NotBeNull();
        body!.Password.Should().Be(newPwd);
        body.Generated.Should().BeFalse();
    }
}
