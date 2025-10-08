using FluentAssertions;
using Helpdesk.Server.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Helpdesk.Tests;

public class AuthorizationPoliciesTests
{
    [Fact]
    public void Registers_AgentOrAdmin_Policy()
    {
        var services = new ServiceCollection();
        services.AddAppAuthorization();
        using var provider = services.BuildServiceProvider();

        var opts = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
        opts.GetPolicy(AuthorizationPolicies.AgentOrAdmin).Should().NotBeNull();

        var policy = opts.GetPolicy(AuthorizationPolicies.AgentOrAdmin)!;
        var rolesReq = policy.Requirements
            .Select(r => new { Req = r, Prop = r.GetType().GetProperty("AllowedRoles") })
            .FirstOrDefault(x => x.Prop is not null);
        rolesReq.Should().NotBeNull("policy should include a roles requirement");
        var allowed = (IEnumerable<string>?)rolesReq!.Prop!.GetValue(rolesReq.Req);
        allowed.Should().BeEquivalentTo(new[] { "Agent", "Admin" });
    }
}
