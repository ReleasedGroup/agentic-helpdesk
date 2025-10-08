namespace Helpdesk.Shared.Contracts;

public record PublicTicketCreateRequest(string Email, string Title, string? Description);
public record PublicTicketCreateResponse(Guid Id, int Number, Guid CustomerAccountId, string Title);

public record TicketListItem(Guid Id, int Number, Guid CustomerAccountId, string Title, string Status, string Priority, DateTime CreatedAt, DateTime UpdatedAt);

public record TicketDetail(
    Guid Id,
    int Number,
    Guid CustomerAccountId,
    string Title,
    string? Description,
    string Status,
    string Priority,
    Guid? AssignedToUserId,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IEnumerable<TicketMessageDto> Messages,
    IEnumerable<string> Tags);

public record TicketMessageDto(Guid Id, Guid TicketId, Guid CustomerAccountId, string AuthorType, string Visibility, string Body, DateTime CreatedAt);

public record AddMessageRequest(Guid CustomerAccountId, string Body, string Visibility = "Public", string AuthorType = "Agent");

// Agent/Admin ticket management
public record TicketCreateRequest(
    Guid CustomerAccountId,
    string Title,
    string? Description,
    string? Priority = null,
    Guid? AssignedToUserId = null);

public record TicketCreateResponse(
    Guid Id,
    int Number,
    Guid CustomerAccountId,
    string Title,
    string Status,
    string Priority);

public record TicketUpdateRequest(
    Guid CustomerAccountId,
    string? Title = null,
    string? Description = null,
    string? Status = null,
    string? Priority = null,
    Guid? AssignedToUserId = null);
