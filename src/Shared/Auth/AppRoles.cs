namespace Helpdesk.Shared.Auth;

/// <summary>
/// Application role names used for authorization.
/// Centralized here to avoid string typos across Server/UI/tests.
/// </summary>
public static class AppRoles
{
    public const string Customer = "Customer";
    public const string Agent = "Agent";
    public const string Admin = "Admin";
    /// <summary>
    /// Virtual actor used when automated actions are performed by the AI agent.
    /// </summary>
    public const string AI = "AI";

    /// <summary>
    /// Convenience for policies that require either Agent or Admin.
    /// </summary>
    public static readonly string[] AgentOrAdmin = [Agent, Admin];
}

