namespace Helpdesk.Server.Components.Shared;

public sealed record PendingFile(string Name, string ContentType, byte[] Content)
{
    public long Size => Content.LongLength;
}

