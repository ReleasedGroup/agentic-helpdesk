using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Helpdesk.Server.Storage;

public sealed class AzureBlobAttachmentStorage : IAttachmentStorage
{
    private readonly BlobContainerClient _container;

    public AzureBlobAttachmentStorage(BlobServiceClient serviceClient, IConfiguration config, ILogger<AzureBlobAttachmentStorage> logger)
    {
        var containerName = config["Storage:Blob:ContainerName"] ?? "attachments";
        _container = serviceClient.GetBlobContainerClient(containerName);
        var create = bool.TryParse(config["Storage:Blob:CreateContainer"], out var flag) ? flag : true;
        if (create)
        {
            try
            {
                _container.CreateIfNotExists(PublicAccessType.None);
            }
            catch (RequestFailedException ex)
            {
                logger.LogWarning(ex, "Failed to ensure blob container exists: {Container}", containerName);
            }
        }
    }

    public async Task<string> UploadAsync(Guid customerAccountId, Guid ticketId, string fileName, string? contentType, Stream content, CancellationToken ct = default)
    {
        var safeName = Path.GetFileName(fileName);
        var blobName = $"attachments/{customerAccountId}/{ticketId}/{Guid.NewGuid()}-{safeName}";
        var blob = _container.GetBlobClient(blobName);
        var headers = new BlobHttpHeaders { ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType };
        await blob.UploadAsync(content, new BlobUploadOptions { HttpHeaders = headers }, ct);
        return blob.Uri.ToString();
    }

    public async Task<Stream> OpenReadAsync(string blobUri, CancellationToken ct = default)
    {
        var blob = new BlobClient(new Uri(blobUri));
        var resp = await blob.DownloadStreamingAsync(cancellationToken: ct);
        return resp.Value.Content;
    }
}
