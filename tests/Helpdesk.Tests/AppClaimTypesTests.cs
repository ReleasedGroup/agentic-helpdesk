using FluentAssertions;
using Helpdesk.Shared.Auth;

namespace Helpdesk.Tests;

public class AppClaimTypesTests
{
    [Fact]
    public void ClaimType_Is_Stable()
    {
        AppClaimTypes.CustomerAccountId.Should().Be("customer_account_id");
    }
}

