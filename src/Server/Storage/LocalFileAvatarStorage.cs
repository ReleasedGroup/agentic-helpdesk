using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Server.Storage;

public sealed class LocalFileAvatarStorage : IAvatarStorage
{
    private readonly string _root;
    private readonly ILogger<LocalFileAvatarStorage> _logger;

    public LocalFileAvatarStorage(IConfiguration config, ILogger<LocalFileAvatarStorage> logger)
    {
        _logger = logger;
        var configuredRoot = config["Storage:Avatar:Root"];
        var home = Environment.GetEnvironmentVariable("HOME");
        var baseRoot = string.IsNullOrWhiteSpace(home) ? AppContext.BaseDirectory : Path.Combine(home!, "data");
        var defaultRoot = Path.Combine(baseRoot, "blobstore");
        var root = string.IsNullOrWhiteSpace(configuredRoot) ? defaultRoot : configuredRoot;
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    public async Task<string> UploadAsync(Guid userId, string fileName, string? contentType, Stream content, CancellationToken ct = default)
    {
        var safeName = string.Join("_", (fileName ?? "avatar").Split(Path.GetInvalidFileNameChars()));
        var relative = Path.Combine("avatars", "agents", userId.ToString(), $"{Guid.NewGuid()}-{safeName}");
        var fullPath = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var fs = File.Create(fullPath);
        await content.CopyToAsync(fs, ct);
        // Use file:// URI for local dev reads via StaticFiles middleware when mapped; for now return absolute path as file URI
        var uri = new Uri(fullPath);
        _logger.LogDebug("Stored avatar at {Path}", fullPath);
        return uri.ToString();
    }
}
