namespace Helpdesk.Server.AI;

public sealed class AiSafetyOptions
{
    // If model-provided or inferred confidence falls below this threshold, escalate/defer
    public double ConfidenceThreshold { get; set; } = 0.6;

    // Maximum number of AI-authored private notes on the ticket before forcing handoff
    public int MaxAiExchangesPerTicket { get; set; } = 3;

    // Soft cap for prompt size sent to the LLM (in characters)
    // Keeps payloads lean and minimizes accidental leakage of verbose content.
    public int MaxPromptChars { get; set; } = 2000;
}
