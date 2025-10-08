namespace Helpdesk.Server.Security;

// Compatibility shim to satisfy DI resolution during SSR navigation
// when older builds referenced an AntiforgeryStateProvider dependency.
public sealed class AntiforgeryStateProvider
{
    public AntiforgeryToken? GetAntiforgeryToken() => null;

    public sealed record AntiforgeryToken(string? Value);
}

