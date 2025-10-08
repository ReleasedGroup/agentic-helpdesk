namespace Helpdesk.Shared.Contracts;

/// <summary>
/// AI action payload emitted by the model. The contract is intentionally simple and strict.
/// - action: required enum in { comment, resolve, assign, defer }
/// - content: optional free-form text when action == comment
/// - kbLinks: optional list of KB article URLs or IDs referenced
/// - reason: optional rationale, mainly used when action == defer
/// </summary>
public record AiAction(
    string Action,
    string? Content = null,
    string[]? KbLinks = null,
    string? Reason = null,
    double? Confidence = null);
