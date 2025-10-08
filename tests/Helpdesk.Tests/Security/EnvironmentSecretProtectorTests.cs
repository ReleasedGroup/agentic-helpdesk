using FluentAssertions;
using Helpdesk.Server.Security;
using Microsoft.AspNetCore.DataProtection;

namespace Helpdesk.Tests.Security;

public class EnvironmentSecretProtectorTests
{
    [Fact]
    public void Protect_Then_Unprotect_RoundTrips()
    {
        var provider = DataProtectionProvider.Create("Helpdesk.Tests");
        var protector = new EnvironmentSecretProtector(provider);

        var plain = "super-secret-value";
        var protectedValue = protector.Protect(plain);
        protectedValue.Should().NotBeNullOrEmpty().And.NotBe(plain);

        var roundTripped = protector.Unprotect(protectedValue);
        roundTripped.Should().Be(plain);
    }
}

