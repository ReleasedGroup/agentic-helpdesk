using System.Security.Claims;
using Helpdesk.Shared.Auth;

namespace Helpdesk.Server.Auth;

/// <summary>
/// Guards customer-scoped operations to ensure a user in the Customer role can only
/// act within their own Customer Account (identified by the <see cref="AppClaimTypes.CustomerAccountId"/> claim).
///
/// Agents/Admins/AI are not restricted by this guard.
/// </summary>
public static class AccountScopeGuard
{
    /// <summary>
    /// Returns true when the current principal is allowed to perform an operation scoped to the given customer account.
    /// - If the user is in the Customer role, the provided <paramref name="customerAccountId"/> must match the user's claim.
    /// - Agents/Admins/AI are allowed for any account id.
    /// - If no user or no identity is present, this guard is neutral (returns true) and other auth should handle access.
    /// </summary>
    public static bool IsOperationAllowed(ClaimsPrincipal? user, Guid customerAccountId)
    {
        // Neutral when no user/identity; other endpoint auth should control access
        if (user is null || user.Identity is null || !user.Identity.IsAuthenticated)
            return true;

        // Only restrict users in the Customer role
        if (user.IsInRole(AppRoles.Customer))
        {
            // If claim is missing or invalid, deny
            if (!user.TryGetCustomerAccountId(out var claimed))
                return false;
            return claimed == customerAccountId;
        }

        // Agents/Admins/AI are unrestricted by this scope guard
        return true;
    }
}

