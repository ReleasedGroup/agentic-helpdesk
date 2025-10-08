namespace Helpdesk.Shared.Contracts;

public record AiAgentSummary(
    Guid Id,
    Guid UserId,
    string Email,
    string Name,
    string? Description,
    bool IsEnabled,
    string? AvatarImageUrl,
    string? Provider,
    string? Model,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record AiAgentCreateRequest(
    string Email,
    string Name,
    string? Description,
    Guid? CustomerAccountId,
    string? Provider,
    string? Model,
    string? SystemPrompt);

public record AiAgentUpdateRequest(
    string Name,
    string? Description,
    bool IsEnabled,
    string? Provider,
    string? Model,
    string? SystemPrompt);

public record AiAgentAvatarUploadResponse(
    string AvatarImageUrl);

public record AiAgentDetail(
    Guid Id,
    Guid UserId,
    string Email,
    string Name,
    string? Description,
    bool IsEnabled,
    string? AvatarImageUrl,
    string? Provider,
    string? Model,
    string? SystemPrompt,
    DateTime CreatedAt,
    DateTime UpdatedAt);
