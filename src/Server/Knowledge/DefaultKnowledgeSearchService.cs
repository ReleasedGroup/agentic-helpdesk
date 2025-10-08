using System.Text.RegularExpressions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Server.Knowledge;

public sealed class DefaultKnowledgeSearchService(ApplicationDbContext db) : IKnowledgeSearchService
{
    private readonly ApplicationDbContext _db = db;

    public async Task<IReadOnlyList<KnowledgeSearchResult>> SearchAsync(
        Guid? customerAccountId,
        string query,
        string? tags = null,
        bool publishedOnly = true,
        int maxResults = 5,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return Array.Empty<KnowledgeSearchResult>();
        if (maxResults is < 1 or > 50) maxResults = 5;

        var q = _db.KnowledgeArticles.AsNoTracking().AsQueryable();

        if (customerAccountId is Guid acc)
            q = q.Where(a => a.CustomerAccountId == null || a.CustomerAccountId == acc);
        else
            q = q.Where(a => a.CustomerAccountId == null);

        if (publishedOnly)
            q = q.Where(a => a.Published);

        var like = query.Trim().ToLowerInvariant();
        // Basic candidate filter using LIKE on title/content/tags
        q = q.Where(a =>
            (a.Title != null && EF.Functions.Like(a.Title.ToLower(), $"%{like}%")) ||
            (a.Content != null && EF.Functions.Like(a.Content.ToLower(), $"%{like}%")) ||
            (a.Tags != null && EF.Functions.Like(a.Tags.ToLower(), $"%{like}%"))
        );

        // Pull a bounded candidate set and score in-memory for better ranking/snippets
        var candidates = await q
            .OrderByDescending(a => a.UpdatedAt)
            .Take(Math.Max(maxResults * 5, 25))
            .Select(a => new
            {
                a.Id,
                a.Title,
                a.Content,
                a.Category,
                a.Tags,
                a.UpdatedAt
            })
            .ToListAsync(ct);

        var terms = SplitTerms(like);
        var results = new List<KnowledgeSearchResult>(candidates.Count);
        foreach (var a in candidates)
        {
            var score = Score(a.Title, a.Content, a.Tags, a.Category, terms);
            if (score <= 0) continue;
            var snippet = BuildSnippet(a.Content, terms, 180);
            var url = BuildPublicUrl(a.Id, customerAccountId);
            results.Add(new KnowledgeSearchResult(a.Id, a.Title, snippet, url, a.Category, a.Tags, score));
        }

        return results
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Title)
            .Take(maxResults)
            .ToList();
    }

    private static string BuildPublicUrl(Guid id, Guid? customerAccountId)
    {
        var basePath = $"/public/kb/{id}";
        return customerAccountId is Guid acc ? $"{basePath}?customerAccountId={acc}" : basePath;
    }

    private static string[] SplitTerms(string q)
        => q.Split(new[] { ' ', '\t', '\r', '\n', '-', '_', '.', ',', ';', ':' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
             .Where(t => t.Length >= 2)
             .Distinct(StringComparer.OrdinalIgnoreCase)
             .ToArray();

    private static double Score(string title, string content, string? tags, string? category, string[] terms)
    {
        double s = 0;
        var tl = title?.ToLowerInvariant() ?? string.Empty;
        var cl = content?.ToLowerInvariant() ?? string.Empty;
        var tagl = tags?.ToLowerInvariant() ?? string.Empty;
        var catl = category?.ToLowerInvariant() ?? string.Empty;
        foreach (var t in terms)
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            if (tl.Contains(t)) s += 3;
            if (cl.Contains(t)) s += 1;
            if (!string.IsNullOrEmpty(tagl) && tagl.Contains(t)) s += 2;
            if (!string.IsNullOrEmpty(catl) && catl.Contains(t)) s += 1.5;
        }
        // Slight recency boost
        return s;
    }

    private static string? BuildSnippet(string? content, string[] terms, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;
        var text = content!;
        var lower = text.ToLowerInvariant();
        int idx = -1;
        foreach (var t in terms)
        {
            idx = lower.IndexOf(t, StringComparison.Ordinal);
            if (idx >= 0) break;
        }
        if (idx < 0)
        {
            // fallback to start
            return text.Length <= maxLen ? text : text[..maxLen] + "…";
        }

        int start = Math.Max(0, idx - maxLen / 3);
        int len = Math.Min(maxLen, text.Length - start);
        var slice = text.Substring(start, len);
        // Collapse whitespace a bit for readability
        slice = Regex.Replace(slice, "\n+", " ").Trim();
        if (start > 0) slice = "…" + slice;
        if (start + len < text.Length) slice += "…";
        return slice;
    }
}

