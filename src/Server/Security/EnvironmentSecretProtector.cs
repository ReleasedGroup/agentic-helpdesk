using Microsoft.AspNetCore.DataProtection;

namespace Helpdesk.Server.Security;

public interface IEnvironmentSecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedText);
}

public class EnvironmentSecretProtector(IDataProtectionProvider provider) : IEnvironmentSecretProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("Helpdesk.EnvironmentSecrets.v1");

    public string Protect(string plaintext) => _protector.Protect(plaintext);
    public string Unprotect(string protectedText) => _protector.Unprotect(protectedText);
}

