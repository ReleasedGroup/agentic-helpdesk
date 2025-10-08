namespace Helpdesk.Server.Storage;

public interface IAttachmentStorage
{
    Task<string> UploadAsync(Guid customerAccountId, Guid ticketId, string fileName, string? contentType, Stream content, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string blobUri, CancellationToken ct = default);
}

