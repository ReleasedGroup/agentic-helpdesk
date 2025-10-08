namespace Helpdesk.Shared.Contracts;

public record KnowledgeSearchResult(
    Guid Id,
    string Title,
    string? Snippet,
    string Url,
    string? Category,
    string? Tags,
    double Score);

