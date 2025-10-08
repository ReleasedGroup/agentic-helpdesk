using FluentAssertions;
using Helpdesk.Shared.Auth;

namespace Helpdesk.Tests;

public class AppRolesTests
{
    [Fact]
    public void Roles_Are_Stable()
    {
        AppRoles.Customer.Should().Be("Customer");
        AppRoles.Agent.Should().Be("Agent");
        AppRoles.Admin.Should().Be("Admin");
        AppRoles.AI.Should().Be("AI");
        AppRoles.AgentOrAdmin.Should().BeEquivalentTo(new[] { "Agent", "Admin" });
    }
}

