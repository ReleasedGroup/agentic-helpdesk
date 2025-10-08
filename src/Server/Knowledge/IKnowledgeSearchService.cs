using Helpdesk.Shared.Contracts;

namespace Helpdesk.Server.Knowledge;

public interface IKnowledgeSearchService
{
    Task<IReadOnlyList<KnowledgeSearchResult>> SearchAsync(
        Guid? customerAccountId,
        string query,
        string? tags = null,
        bool publishedOnly = true,
        int maxResults = 5,
        CancellationToken ct = default);
}

