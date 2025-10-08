namespace Helpdesk.Server.Storage;

public sealed class LocalFileAttachmentStorage : IAttachmentStorage
{
    private readonly string _root;
    private readonly ILogger<LocalFileAttachmentStorage> _logger;

    public LocalFileAttachmentStorage(IConfiguration config, ILogger<LocalFileAttachmentStorage> logger)
    {
        _logger = logger;
        var configuredRoot = config["Storage:Local:Root"];
        var home = Environment.GetEnvironmentVariable("HOME");
        var baseRoot = string.IsNullOrWhiteSpace(home) ? AppContext.BaseDirectory : Path.Combine(home!, "data");
        var defaultRoot = Path.Combine(baseRoot, "blobstore");
        var root = string.IsNullOrWhiteSpace(configuredRoot) ? defaultRoot : configuredRoot;
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    public async Task<string> UploadAsync(Guid customerAccountId, Guid ticketId, string fileName, string? contentType, Stream content, CancellationToken ct = default)
    {
        var safeName = Path.GetFileName(fileName);
        var relative = Path.Combine("attachments", customerAccountId.ToString(), ticketId.ToString(), $"{Guid.NewGuid()}-{safeName}");
        var fullPath = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var fs = File.Create(fullPath);
        await content.CopyToAsync(fs, ct);
        // Return pseudo-URI using file scheme-esque path
        return new Uri(fullPath).AbsoluteUri;
    }

    public Task<Stream> OpenReadAsync(string blobUri, CancellationToken ct = default)
    {
        var path = new Uri(blobUri).LocalPath;
        Stream stream = File.OpenRead(path);
        return Task.FromResult(stream);
    }
}
