using System.Security.Claims;

namespace Helpdesk.Shared.Auth;

/// <summary>
/// Helpful extensions for working with the current user/claims.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// Attempts to read the Customer Account Id (tenant scope) from the user's claims.
    /// </summary>
    public static bool TryGetCustomerAccountId(this ClaimsPrincipal? user, out Guid customerAccountId)
    {
        customerAccountId = default;
        var value = user?.FindFirst(AppClaimTypes.CustomerAccountId)?.Value;
        return Guid.TryParse(value, out customerAccountId);
    }
}
