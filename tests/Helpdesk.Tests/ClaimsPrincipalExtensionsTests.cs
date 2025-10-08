using System.Security.Claims;
using FluentAssertions;
using Helpdesk.Shared.Auth;

namespace Helpdesk.Tests;

public class ClaimsPrincipalExtensionsTests
{
    [Fact]
    public void TryGetCustomerAccountId_ReturnsFalse_WhenMissing()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity());
        user.TryGetCustomerAccountId(out var id).Should().BeFalse();
        id.Should().Be(Guid.Empty);
    }

    [Fact]
    public void TryGetCustomerAccountId_ReturnsTrue_WhenPresent()
    {
        var expected = Guid.NewGuid();
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(AppClaimTypes.CustomerAccountId, expected.ToString())
        }, authenticationType: "test");
        var user = new ClaimsPrincipal(identity);

        user.TryGetCustomerAccountId(out var id).Should().BeTrue();
        id.Should().Be(expected);
    }
}

