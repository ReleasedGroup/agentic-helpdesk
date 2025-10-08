using System.Text;
using System.Text.Json.Nodes;
using Helpdesk.Server.Data;
using Helpdesk.Server.Knowledge;
using Helpdesk.Server.Notifications;
using Helpdesk.Server.Security;
using Helpdesk.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace Helpdesk.Server.AI;

public interface IAiTriageService
{
    Task<int> ProcessAsync(int maxTickets, CancellationToken ct = default);
}

public sealed class AiTriageService(
    ApplicationDbContext db,
    IOpenAiClient ai,
    IKnowledgeSearchService kb,
    IAuditLogger audit,
    IRealtimeNotifier realtime,
    Helpdesk.Server.Security.ISensitiveDataRedactor redactor,
    Microsoft.Extensions.Options.IOptions<AiSafetyOptions> safetyOptions,
    ILogger<AiTriageService> logger) : IAiTriageService
{
    private readonly ApplicationDbContext _db = db;
    private readonly IOpenAiClient _ai = ai;
    private readonly IKnowledgeSearchService _kb = kb;
    private readonly IAuditLogger _audit = audit;
    private readonly IRealtimeNotifier _realtime = realtime;
    private readonly Helpdesk.Server.Security.ISensitiveDataRedactor _redactor = redactor;
    private readonly AiSafetyOptions _safety = safetyOptions.Value;
    private readonly ILogger<AiTriageService> _logger = logger;

    public async Task<int> ProcessAsync(int maxTickets, CancellationToken ct = default)
    {
        if (maxTickets <= 0) return 0;

        // Find candidates: unassigned New tickets
        var candidates = await _db.Tickets.AsNoTracking()
            .Where(t => t.Status == TicketStatus.New && t.AssignedToUserId == null)
            .OrderBy(t => t.CreatedAt)
            .Take(maxTickets)
            .Select(t => new { t.Id, t.Number, t.CustomerAccountId, t.Title, t.Description })
            .ToListAsync(ct);

        if (candidates.Count == 0) return 0;

        var processed = 0;
        foreach (var t in candidates)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                using var activity = new Activity("ai.triage").Start();
                using var scope = _logger.BeginScope(new Dictionary<string, object?>
                {
                    ["ai.ticketId"] = t.Id,
                    ["ai.ticketNumber"] = t.Number,
                    ["ai.customerAccountId"] = t.CustomerAccountId,
                    ["traceId"] = Activity.Current?.TraceId.ToString() ?? activity.TraceId.ToString(),
                });
                var overall = Stopwatch.StartNew();
                // Choose an enabled AI agent (prefer account-specific, then global)
                var agent = await _db.AiAgentProfiles.AsNoTracking()
                    .Where(p => p.IsEnabled && (p.CustomerAccountId == t.CustomerAccountId || p.CustomerAccountId == null))
                    .OrderByDescending(p => p.CustomerAccountId == t.CustomerAccountId) // prefer scoped
                    .ThenBy(p => p.Name)
                    .FirstOrDefaultAsync(ct);

                if (agent is null)
                {
                    _logger.LogDebug("No enabled AI agent found; skipping ticket {TicketNumber}", t.Number);
                    continue;
                }

                // Safety: redact PII/secrets prior to search/LLM and detect sensitivity
                var (redTitle, titleSensitive) = _redactor.Redact(t.Title);
                var (redDesc, descSensitive) = _redactor.Redact(t.Description);
                var sensitive = titleSensitive || descSensitive;

                // Check AI exchanges on ticket to avoid loops
                var exchangeCount = await _db.TicketMessages.AsNoTracking()
                    .Where(m => m.TicketId == t.Id && m.AuthorType == MessageAuthorType.AI)
                    .CountAsync(ct);
                if (sensitive || exchangeCount >= Math.Max(0, _safety.MaxAiExchangesPerTicket))
                {
                    // Escalate: add a private note and skip AI call
                    await ApplyAsync(t.Id, t.CustomerAccountId, t.Number, agent.UserId,
                        new AiAction("defer", Reason: sensitive ? "Sensitive content detected and redacted; handing off to human." : "Max AI exchanges reached; handing off to human."), ct);
                    processed++;
                    continue;
                }

                // Build lightweight RAG context on redacted text
                // Data minimization: cap the redacted text to avoid oversharing
                var max = Math.Max(500, _safety.MaxPromptChars);
                string Cap(string? s) => string.IsNullOrWhiteSpace(s) ? string.Empty : (s!.Length <= max ? s : s[..max]);
                var query = string.Join(' ', new[] { Cap(redTitle), Cap(redDesc) }.Where(s => !string.IsNullOrWhiteSpace(s)));
                var kbResults = await _kb.SearchAsync(t.CustomerAccountId, query, tags: null, publishedOnly: true, maxResults: 3, ct);
                // For context, cap title eagerly but let BuildContextText apply truncation marker for description
                var ctx = BuildContextText(t.Number, Cap(redTitle), redDesc, kbResults, max);

                // Compose messages
                var system = AiActionParser.BuildSystemPrompt(agent.SystemPrompt);
                var req = new JsonObject
                {
                    ["messages"] = new JsonArray
                    {
                        new JsonObject { ["role"] = "system", ["content"] = system },
                        new JsonObject { ["role"] = "user", ["content"] = ctx }
                    }
                };

                _logger.LogDebug("AI triage calling model for ticket #{Number}", t.Number);
                var resp = await _ai.ChatAsync(req, ct);
                var content = resp?["choices"]?[0]?["message"]?["content"]?.ToString();

                var (action, valid, error) = AiActionParser.Parse(content);
                if (!valid)
                {
                    _logger.LogInformation("AI output invalid for ticket #{Number}: {Reason}", t.Number, error);
                }

                // Safety: low confidence override
                var effectiveConfidence = action.Confidence ?? InferConfidence(action);
                if (effectiveConfidence < _safety.ConfidenceThreshold)
                {
                    action = action with { Action = "defer", Reason = "Low confidence response; handing off to human." };
                }

                await ApplyAsync(t.Id, t.CustomerAccountId, t.Number, agent.UserId, action, ct);
                overall.Stop();
                _logger.LogInformation(
                    "AI triage decision (action={Action}, ticket={TicketNumber}, aiUser={AiUserId}, sensitive={Sensitive}, kb_hits={KbHits}, duration_ms={DurationMs})",
                    action.Action,
                    t.Number,
                    agent.UserId,
                    sensitive,
                    kbResults?.Count ?? 0,
                    overall.ElapsedMilliseconds);
                processed++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "AI triage failed for ticket #{Number}", t.Number);
            }
        }

        return processed;
    }

    private static string BuildContextText(int number, string title, string? description, IReadOnlyList<KnowledgeSearchResult> kb, int max)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Ticket #{number}: {title}");
        if (!string.IsNullOrWhiteSpace(description))
        {
            sb.AppendLine();
            sb.AppendLine("Description:");
            var desc = description!.Trim();
            if (desc.Length > max)
            {
                desc = desc[..max] + "\n[TRUNCATED]";
            }
            sb.AppendLine(desc);
        }

        if (kb.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Relevant Knowledge Base:");
            var i = 1;
            foreach (var r in kb)
            {
                // Keep snippets compact
                var snippet = r.Snippet ?? string.Empty;
                if (snippet.Length > 240) snippet = snippet[..240] + "…";
                sb.AppendLine($"[{i}] {r.Title} — {snippet} (URL: {r.Url})");
                i++;
            }
        }
        return sb.ToString();
    }

    private async Task ApplyAsync(Guid ticketId, Guid customerAccountId, int number, Guid aiUserId, AiAction action, CancellationToken ct)
    {
        var ticket = await _db.Tickets.FirstOrDefaultAsync(x => x.Id == ticketId && x.CustomerAccountId == customerAccountId, ct);
        if (ticket is null) return; // ticket deleted or moved

        // Compose internal note for traceability
        string ComposeNote()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"AI action: {action.Action}");
            if (!string.IsNullOrWhiteSpace(action.Content))
            {
                sb.AppendLine();
                sb.AppendLine(action.Content!.Trim());
            }
            if (!string.IsNullOrWhiteSpace(action.Reason))
            {
                sb.AppendLine();
                sb.AppendLine($"Reason: {action.Reason}");
            }
            if (action.KbLinks is { Length: > 0 })
            {
                sb.AppendLine();
                sb.AppendLine("KB Links:");
                foreach (var link in action.KbLinks!) sb.AppendLine("- " + link);
            }
            return sb.ToString();
        }

        var note = ComposeNote();

        switch (action.Action)
        {
            case "comment":
                _db.TicketMessages.Add(new TicketMessage
                {
                    TicketId = ticket.Id,
                    CustomerAccountId = ticket.CustomerAccountId,
                    AuthorUserId = aiUserId,
                    AuthorType = MessageAuthorType.AI,
                    Visibility = MessageVisibility.Private, // draft by default
                    Body = note
                });
                break;

            case "resolve":
                ticket.Status = TicketStatus.Resolved;
                _db.TicketMessages.Add(new TicketMessage
                {
                    TicketId = ticket.Id,
                    CustomerAccountId = ticket.CustomerAccountId,
                    AuthorUserId = aiUserId,
                    AuthorType = MessageAuthorType.AI,
                    Visibility = MessageVisibility.Private,
                    Body = note
                });
                break;

            case "assign":
                // Assign to the AI agent user for visibility; humans can reassign as needed
                ticket.AssignedToUserId = aiUserId;
                _db.TicketMessages.Add(new TicketMessage
                {
                    TicketId = ticket.Id,
                    CustomerAccountId = ticket.CustomerAccountId,
                    AuthorUserId = aiUserId,
                    AuthorType = MessageAuthorType.AI,
                    Visibility = MessageVisibility.Private,
                    Body = note
                });
                break;

            default:
                // defer or unknown – add a brief internal note only
                _db.TicketMessages.Add(new TicketMessage
                {
                    TicketId = ticket.Id,
                    CustomerAccountId = ticket.CustomerAccountId,
                    AuthorUserId = aiUserId,
                    AuthorType = MessageAuthorType.AI,
                    Visibility = MessageVisibility.Private,
                    Body = note
                });
                // Move status to Open to signal human handoff
                if (ticket.Status == TicketStatus.New)
                    ticket.Status = TicketStatus.Open;
                break;
        }

        ticket.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        _audit.Log(
            "ai.triage.action",
            new
            {
                ticket.Id,
                ticket.Number,
                ticket.CustomerAccountId,
                AiUserId = aiUserId,
                Action = action.Action,
                action.Content,
                action.KbLinks,
                action.Reason
            });
        try { await _realtime.NotifyTicketUpdatedAsync(ticket.CustomerAccountId, $"Ticket #{number} updated by AI triage"); } catch { /* non-fatal */ }
    }

    private static double InferConfidence(AiAction action)
    {
        // Heuristics: resolve without reason -> low; comment with short content -> low; defer -> zero.
        if (string.Equals(action.Action, "defer", StringComparison.OrdinalIgnoreCase)) return 0;
        if (string.Equals(action.Action, "resolve", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(action.Reason) ? 0.3 : 0.7;
        if (string.Equals(action.Action, "comment", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(action.Content) || action.Content!.Length < 30 ? 0.4 : 0.7;
        if (string.Equals(action.Action, "assign", StringComparison.OrdinalIgnoreCase))
            return 0.5; // neutral
        return 0.0;
    }
}
