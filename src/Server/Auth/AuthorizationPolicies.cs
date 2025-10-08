using Helpdesk.Shared.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Server.Auth;

/// <summary>
/// Central registration for authorization policies used in the application.
/// Keeps policy names discoverable and enforces consistent requirements.
/// </summary>
public static class AuthorizationPolicies
{
    public const string AgentOrAdmin = "AgentOrAdmin";

    /// <summary>
    /// Adds application authorization and registers common policies.
    /// Safe to call without configuring authentication; it only wires policies.
    /// </summary>
    public static IServiceCollection AddAppAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(AgentOrAdmin, policy =>
                policy.RequireRole(AppRoles.AgentOrAdmin));

        return services;
    }
}

