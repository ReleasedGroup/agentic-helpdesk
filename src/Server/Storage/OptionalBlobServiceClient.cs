using Azure.Storage.Blobs;

namespace Helpdesk.Server.Storage;

public sealed class OptionalBlobServiceClient
{
    public BlobServiceClient? Client { get; }
    public OptionalBlobServiceClient(BlobServiceClient? client) => Client = client;
}

