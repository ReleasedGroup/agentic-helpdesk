namespace Helpdesk.Shared.Contracts;

public record AttachmentDto(
    Guid Id,
    Guid TicketId,
    Guid CustomerAccountId,
    string FileName,
    string? ContentType,
    string BlobUri,
    long Size,
    DateTime CreatedAt);

