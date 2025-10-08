using Helpdesk.Server.Data;
using Helpdesk.Server.Security;
using Helpdesk.Shared.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Helpdesk.Server.Auth;

internal static class AuthEndpoints
{
    public static async Task<IResult> LoginAsync([FromServices] SignInManager<ApplicationUser> signInManager, [FromServices] UserManager<ApplicationUser> userManager, [FromServices] IAuditLogger audit, HttpContext http)
    {
        string? email = null, password = null, returnUrl = null; bool remember = false;
        if (http.Request.HasFormContentType)
        {
            var form = await http.Request.ReadFormAsync();
            email = form["email"].FirstOrDefault();
            password = form["password"].FirstOrDefault();
            returnUrl = form["returnUrl"].FirstOrDefault();
            remember = string.Equals(form["rememberMe"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);
        }
        else if (http.Request.ContentType?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true)
        {
            var body = await System.Text.Json.JsonSerializer.DeserializeAsync<LoginBody>(http.Request.Body);
            email = body?.Email; password = body?.Password; remember = body?.RememberMe ?? false; returnUrl = body?.ReturnUrl;
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            return Results.Redirect("/login?e=1");

        var user = await userManager.FindByEmailAsync(email!);
        if (user is not null && await userManager.CheckPasswordAsync(user, password!))
        {
            // Guard: AI users are service accounts and must not log in via normal flows
            if (await userManager.IsInRoleAsync(user, AppRoles.AI))
            {
                audit.Log("auth.login.blocked_ai", new { user.Id, Email = email });
                return Results.Redirect("/login?e=1");
            }
            await signInManager.SignInAsync(user, remember);
            audit.Log("auth.login.success", new { user.Id, Email = email });
            return Results.Redirect(string.IsNullOrWhiteSpace(returnUrl) ? "/" : returnUrl);
        }
        audit.Log("auth.login.failure", new { Email = email });
        return Results.Redirect("/login?e=1");
    }

    public static async Task<IResult> LogoutAsync([FromServices] SignInManager<ApplicationUser> signInManager, [FromServices] IAuditLogger audit, string? returnUrl)
    {
        await signInManager.SignOutAsync();
        audit.Log("auth.logout");
        return Results.Redirect(string.IsNullOrWhiteSpace(returnUrl) ? "/" : returnUrl);
    }
}
