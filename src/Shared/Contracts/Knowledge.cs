namespace Helpdesk.Shared.Contracts;

public record KnowledgeArticleDto(
    Guid Id,
    Guid? CustomerAccountId,
    string Title,
    string Content,
    string? Category,
    string? Tags,
    bool Published,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record KnowledgeArticleCreateRequest(
    string Title,
    string Content,
    string? Category = null,
    string? Tags = null,
    bool Published = false,
    Guid? CustomerAccountId = null);

public record KnowledgeArticleUpdateRequest(
    string? Title = null,
    string? Content = null,
    string? Category = null,
    string? Tags = null,
    bool? Published = null,
    Guid? CustomerAccountId = null);

public record KnowledgeCategorySummary(
    string Name,
    int Count);
