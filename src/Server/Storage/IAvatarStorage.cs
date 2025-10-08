namespace Helpdesk.Server.Storage;

public interface IAvatarStorage
{
    Task<string> UploadAsync(Guid userId, string fileName, string? contentType, Stream content, CancellationToken ct = default);
}

