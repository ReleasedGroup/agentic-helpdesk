namespace Helpdesk.Server.Attachments;

public sealed class AttachmentUploadOptions
{
    // Default 10 MB limit
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;

    // Allowed MIME types (case-insensitive)
    public string[]? AllowedContentTypes { get; set; } =
    [
        "image/png",
        "image/jpeg",
        "image/gif",
        "application/pdf",
        "text/plain",
        "text/csv",
        "application/zip",
        "application/json"
    ];

    // Allowed file extensions (with dot, case-insensitive)
    public string[]? AllowedExtensions { get; set; } =
    [
        ".png", ".jpg", ".jpeg", ".gif",
        ".pdf", ".txt", ".csv", ".zip", ".json", ".log"
    ];
}

