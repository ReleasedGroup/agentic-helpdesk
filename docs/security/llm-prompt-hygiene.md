# LLM Prompt Hygiene & Safety Checklist

Use this checklist when working on any AI/LLM integration (agents, prompts, model calls). It codifies prompt hygiene, PII redaction, secret handling, and data minimization practices.

Operational defaults are implemented in code; verify changes continue to adhere to these items.

Prompt Composition
- Minimize data: only include fields needed to answer the user’s question (title, short description, top KB snippets).
- Cap size: server enforces `AiSafety:MaxPromptChars` (default 2000) to truncate long titles/descriptions and KB snippets.
- RAG only: use `IKnowledgeSearchService` to ground with published KB context instead of pasting long histories.
- Strict output schema: use `AiActionParser.BuildSystemPrompt()` with the JSON action schema to avoid free‑form responses.

Sensitive Data Handling
- Redact PII/secrets before any model call using `ISensitiveDataRedactor` (emails, phones, IPs, SSNs, credit cards, API keys/tokens, GUIDs).
- If sensitive content is detected, bypass the LLM and escalate to humans. The system posts a Private AI note and opens the ticket.
- Never include environment `secrets` or raw credentials in prompts. Environment secrets are excluded from APIs by design.

Secrets & Configuration
- Store `OPENAI_API_KEY` only in environment/app settings or a secret store. Never commit keys.
- The application never logs the API key or prompt content; logs include model name, sizes, status, and duration only.
- Use feature flags to gate usage: `AI__Enabled`, `AiTriage__Enabled`.

Observability & Safety
- Log decisions with `traceId`, ticket number, action, KB hit count, and duration; do not log raw prompts or PII.
- Human‑in‑the‑loop: AI comments default to Private for review; low confidence responses are deferred.
- Loop guard: after `AiSafety:MaxAiExchangesPerTicket` AI notes, defer to humans automatically.

Testing
- Unit tests cover: redaction/escalation, low‑confidence deferral, prompt size capping, OpenAI client retry behavior, observability scopes.
- Integration tests verify KB linking and AI triage flow deterministically with a fake `IOpenAiClient`.

Configuration Reference
- `AiSafety:ConfidenceThreshold` (0–1, default 0.6)
- `AiSafety:MaxAiExchangesPerTicket` (int, default 3)
- `AiSafety:MaxPromptChars` (int, default 2000)
- `AI__Enabled` (bool), `AiTriage__Enabled` (bool)

Review Steps Before Merging
- [ ] Prompts include only redacted, necessary fields and KB snippets
- [ ] Added/updated tests for any changes touching AI paths
- [ ] Verified logs contain metadata only (no prompt content/PII)
- [ ] Verified build and tests pass locally without warnings
- [ ] Updated docs if behavior/config changed

