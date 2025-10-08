using System.Text.RegularExpressions;

namespace Helpdesk.Server.Security;

public interface ISensitiveDataRedactor
{
    (string Redacted, bool SensitiveFound) Redact(string? input);
}

/// <summary>
/// Best-effort redactor for common PII/secrets patterns. Conservative: prefers false positives.
/// Avoids logging or leaking raw content; replaces with bracketed tokens.
/// </summary>
public sealed class SensitiveDataRedactor : ISensitiveDataRedactor
{
    private static readonly Regex Email = new(@"[a-zA-Z0-9_.+-]+@[a-zA-Z0-9-]+\.[a-zA-Z0-9-.]+", RegexOptions.Compiled);
    private static readonly Regex Ipv4 = new(@"\b(?:(?:2[0-5]{2}|1?\d{1,2})\.){3}(?:2[0-5]{2}|1?\d{1,2})\b", RegexOptions.Compiled);
    private static readonly Regex Phone = new(@"(?:(?:\+?\d{1,3}[ .-]?)?(?:\(\d{3}\)|\d{3})[ .-]?\d{3}[ .-]?\d{4})", RegexOptions.Compiled);
    private static readonly Regex Ssn = new(@"\b\d{3}-?\d{2}-?\d{4}\b", RegexOptions.Compiled);
    private static readonly Regex Cc = new(@"\b(?:4[0-9]{12}(?:[0-9]{3})?|5[1-5][0-9]{14}|3[47][0-9]{13}|6(?:011|5[0-9]{2})[0-9]{12})\b", RegexOptions.Compiled);
    private static readonly Regex ApiKeyLike = new(@"(?i)(api[_-]?key|secret|token|pwd|password)\s*[:=]\s*([""']?)([^""'\n\r]{6,})([""']?)", RegexOptions.Compiled);
    private static readonly Regex Guid = new(@"[a-f0-9]{8}-[a-f0-9]{4}-[1-5][a-f0-9]{3}-[89ab][a-f0-9]{3}-[a-f0-9]{12}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public (string Redacted, bool SensitiveFound) Redact(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return (string.Empty, false);
        var text = input!;
        var found = false;

        string Replace(Regex re, string token)
        {
            var replaced = re.Replace(text, m => { found = true; return token; });
            text = replaced;
            return text;
        }

        Replace(Email, "[REDACTED_EMAIL]");
        Replace(Phone, "[REDACTED_PHONE]");
        Replace(Ipv4, "[REDACTED_IP]");
        Replace(Ssn, "[REDACTED_SSN]");
        Replace(Cc, "[REDACTED_CC]");
        text = ApiKeyLike.Replace(text, m => { found = true; return m.Groups[1].Value + ": [REDACTED_SECRET]"; });
        Replace(Guid, "[REDACTED_GUID]");

        return (text, found);
    }
}
