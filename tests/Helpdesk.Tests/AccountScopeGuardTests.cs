using System.Security.Claims;
using FluentAssertions;
using Helpdesk.Server.Auth;
using Helpdesk.Shared.Auth;

namespace Helpdesk.Tests;

public class AccountScopeGuardTests
{
    [Fact]
    public void Allows_When_NoUser()
    {
        AccountScopeGuard.IsOperationAllowed(null, Guid.NewGuid()).Should().BeTrue();
    }

    [Fact]
    public void Denies_Customer_When_Claim_Missing()
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, AppRoles.Customer)
        }, authenticationType: "test");
        var user = new ClaimsPrincipal(identity);
        AccountScopeGuard.IsOperationAllowed(user, Guid.NewGuid()).Should().BeFalse();
    }

    [Fact]
    public void Denies_Customer_When_Claim_Does_Not_Match()
    {
        var claimed = Guid.NewGuid();
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, AppRoles.Customer),
            new Claim(AppClaimTypes.CustomerAccountId, claimed.ToString())
        }, authenticationType: "test");
        var user = new ClaimsPrincipal(identity);
        AccountScopeGuard.IsOperationAllowed(user, Guid.NewGuid()).Should().BeFalse();
    }

    [Fact]
    public void Allows_Customer_When_Claim_Matches()
    {
        var claimed = Guid.NewGuid();
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, AppRoles.Customer),
            new Claim(AppClaimTypes.CustomerAccountId, claimed.ToString())
        }, authenticationType: "test");
        var user = new ClaimsPrincipal(identity);
        AccountScopeGuard.IsOperationAllowed(user, claimed).Should().BeTrue();
    }

    [Theory]
    [InlineData(AppRoles.Agent)]
    [InlineData(AppRoles.Admin)]
    [InlineData(AppRoles.AI)]
    public void Allows_Agent_Admin_AI_For_Any_Account(string role)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, role)
        }, authenticationType: "test");
        var user = new ClaimsPrincipal(identity);
        AccountScopeGuard.IsOperationAllowed(user, Guid.NewGuid()).Should().BeTrue();
    }
}

