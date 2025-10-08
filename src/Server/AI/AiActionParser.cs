using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Helpdesk.Shared.Contracts;

namespace Helpdesk.Server.AI;

public static class AiActionParser
{
    private static readonly HashSet<string> AllowedActions = new(["comment", "resolve", "assign", "defer"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Attempts to parse an AI action from arbitrary model output. The method is defensive:
    /// - extracts the first balanced JSON object if the output contains extra text or code fences
    /// - validates required/optional fields and allowed values
    /// - on any error, returns a safe fallback action "defer" with a reason capturing the issue (truncated)
    /// </summary>
    public static (AiAction Action, bool IsValid, string? Error) Parse(string? modelOutput)
    {
        if (string.IsNullOrWhiteSpace(modelOutput))
        {
            return (new AiAction("defer", Reason: "Empty AI output"), false, "empty");
        }

        // Extract JSON from code fences if present
        var text = StripCodeFences(modelOutput!);

        // Try to extract first balanced JSON object if extra prose exists
        var jsonSlice = ExtractFirstJsonObject(text) ?? text.Trim();

        try
        {
            var node = JsonNode.Parse(jsonSlice) as JsonObject;
            if (node is null)
            {
                return Defer($"Output is not a JSON object: {Trunc(text)}");
            }

            if (!node.TryGetPropertyValue("action", out var actionNode) || actionNode is null || actionNode.GetValueKind() != JsonValueKind.String)
            {
                return Defer("Missing or non-string 'action'");
            }

            var action = actionNode!.GetValue<string>();
            if (!AllowedActions.Contains(action))
            {
                return Defer($"Unknown action '{action}'");
            }

            string? content = null;
            if (node.TryGetPropertyValue("content", out var contentNode) && contentNode is not null && contentNode.GetValueKind() != JsonValueKind.Null)
            {
                if (contentNode.GetValueKind() != JsonValueKind.String)
                    return Defer("'content' must be a string when present");
                content = contentNode.GetValue<string>();
            }

            string? reason = null;
            if (node.TryGetPropertyValue("reason", out var reasonNode) && reasonNode is not null && reasonNode.GetValueKind() != JsonValueKind.Null)
            {
                if (reasonNode.GetValueKind() != JsonValueKind.String)
                    return Defer("'reason' must be a string when present");
                reason = reasonNode.GetValue<string>();
            }

            string[]? kbLinks = null;
            if (node.TryGetPropertyValue("kbLinks", out var linksNode) && linksNode is not null && linksNode.GetValueKind() != JsonValueKind.Null)
            {
                if (linksNode is not JsonArray arr)
                    return Defer("'kbLinks' must be an array of strings when present");

                var tmp = new List<string>(arr.Count);
                foreach (var item in arr)
                {
                    if (item is null || item.GetValueKind() != JsonValueKind.String)
                        return Defer("'kbLinks' items must be strings");
                    tmp.Add(item.GetValue<string>());
                }
                kbLinks = tmp.ToArray();
            }

            double? confidence = null;
            if (node.TryGetPropertyValue("confidence", out var confNode) && confNode is not null && confNode.GetValueKind() != JsonValueKind.Null)
            {
                if (confNode.GetValueKind() != JsonValueKind.Number)
                    return Defer("'confidence' must be a number between 0 and 1");
                var val = confNode.GetValue<double>();
                if (double.IsNaN(val) || val < 0 || val > 1)
                    return Defer("'confidence' must be within [0,1]");
                confidence = val;
            }

            return (new AiAction(action.ToLowerInvariant(), content, kbLinks, reason, confidence), true, null);
        }
        catch (JsonException)
        {
            return Defer($"Invalid JSON: {Trunc(jsonSlice)}");
        }

        static (AiAction, bool, string?) Defer(string reason)
            => (new AiAction("defer", Reason: Trunc(reason)), false, reason);
    }

    public static string ActionJsonSchema => """
    {
      "$schema": "https://json-schema.org/draft/2020-12/schema",
      "title": "Helpdesk AI Action",
      "type": "object",
      "additionalProperties": false,
      "required": ["action"],
      "properties": {
        "action": { "type": "string", "enum": ["comment", "resolve", "assign", "defer"] },
        "content": { "type": "string" },
        "kbLinks": {
          "type": "array",
          "items": { "type": "string" }
        },
        "reason": { "type": "string" },
        "confidence": { "type": "number", "minimum": 0, "maximum": 1 }
      }
    }
    """;

    public static string BuildSystemPrompt(string? custom = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are an AI Agent assisting helpdesk agents. Output STRICT JSON only.");
        sb.AppendLine("Do not include markdown, code fences, or explanations.");
        sb.AppendLine("Your response MUST validate against this JSON Schema:");
        sb.AppendLine(ActionJsonSchema);
        sb.AppendLine();
        sb.AppendLine("Guidelines:");
        sb.AppendLine("- Use 'comment' to add a helpful note to the ticket. Put the note in 'content'.");
        sb.AppendLine("- Use 'resolve' when the solution is clear and safe. Explain in 'reason'.");
        sb.AppendLine("- Use 'assign' only when a specific human role must act. Explain in 'reason'.");
        sb.AppendLine("- Use 'defer' when uncertain or when you need escalation. Explain in 'reason'.");
        if (!string.IsNullOrWhiteSpace(custom))
        {
            sb.AppendLine();
            sb.AppendLine(custom);
        }
        return sb.ToString();
    }

    private static string StripCodeFences(string s)
    {
        var trimmed = s.Trim();
        if (trimmed.StartsWith("```"))
        {
            // Remove leading fence and any language hint, then trailing fence
            var idx = trimmed.IndexOf('\n');
            if (idx > 0)
            {
                trimmed = trimmed.Substring(idx + 1);
            }
            if (trimmed.EndsWith("```"))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 3);
            }
        }
        return trimmed.Trim();
    }

    private static string? ExtractFirstJsonObject(string s)
    {
        int depth = 0;
        int start = -1;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '{')
            {
                if (depth == 0) start = i;
                depth++;
            }
            else if (s[i] == '}')
            {
                if (depth > 0) depth--;
                if (depth == 0 && start >= 0)
                {
                    return s.Substring(start, i - start + 1);
                }
            }
        }
        return null;
    }

    private static string Trunc(string s, int max = 300)
        => s.Length <= max ? s : s[..max] + "…";
}
