using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Server.Storage;

public sealed class AzureBlobAvatarStorage : IAvatarStorage
{
    private readonly BlobContainerClient _container;
    private readonly ILogger<AzureBlobAvatarStorage> _logger;

    public AzureBlobAvatarStorage(BlobServiceClient serviceClient, IConfiguration config, ILogger<AzureBlobAvatarStorage> logger)
    {
        _logger = logger;
        var containerName = config["Storage:Blob:ContainerName"] ?? "attachments";
        _container = serviceClient.GetBlobContainerClient(containerName);
        try
        {
            _container.CreateIfNotExists(PublicAccessType.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to ensure blob container exists: {Container}", containerName);
        }
    }

    public async Task<string> UploadAsync(Guid userId, string fileName, string? contentType, Stream content, CancellationToken ct = default)
    {
        var safeName = string.Join("_", (fileName ?? "avatar").Split(Path.GetInvalidFileNameChars()));
        var blobName = $"avatars/agents/{userId}/{Guid.NewGuid()}-{safeName}";
        var blob = _container.GetBlobClient(blobName);
        var headers = new BlobHttpHeaders { ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType };
        await blob.UploadAsync(content, new BlobUploadOptions { HttpHeaders = headers }, ct);
        return blob.Uri.ToString();
    }
}

