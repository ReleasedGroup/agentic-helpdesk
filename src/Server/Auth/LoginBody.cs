namespace Helpdesk.Server.Auth;

internal sealed record LoginBody(string Email, string Password, bool RememberMe, string? ReturnUrl);

