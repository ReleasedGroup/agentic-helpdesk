namespace Helpdesk.Server.Avatars;

public sealed class AvatarUploadOptions
{
    // Default 2 MB limit
    public long MaxFileSizeBytes { get; set; } = 2 * 1024 * 1024;

    // Allowed MIME types (images only)
    public string[] AllowedContentTypes { get; set; } =
    [
        "image/png",
        "image/jpeg",
        "image/gif",
        "image/webp",
        "image/svg+xml"
    ];

    // Allowed file extensions (with dot)
    public string[] AllowedExtensions { get; set; } =
    [
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg"
    ];
}

