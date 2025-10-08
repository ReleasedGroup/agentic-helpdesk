using System.Net.Http.Headers;
using System.Net;

namespace Helpdesk.Server.Components.Util;

/// <summary>
/// HttpContent that streams from an input stream and reports upload progress.
/// </summary>
public sealed class ProgressStreamContent : HttpContent
{
    private readonly Stream _source;
    private readonly long _length;
    private readonly IProgress<long>? _progress;
    private readonly int _bufferSize;

    public ProgressStreamContent(Stream source, long length, IProgress<long>? progress = null, int bufferSize = 81920)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _length = length >= 0 ? length : throw new ArgumentOutOfRangeException(nameof(length));
        _progress = progress;
        _bufferSize = bufferSize > 0 ? bufferSize : 81920;
        Headers.ContentLength = _length;
    }

    protected override bool TryComputeLength(out long length)
    {
        length = _length;
        return true;
    }

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        var buffer = new byte[_bufferSize];
        long totalRead = 0;
        int read;
        while ((read = await _source.ReadAsync(buffer.AsMemory(0, buffer.Length)).ConfigureAwait(false)) > 0)
        {
            await stream.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
            totalRead += read;
            _progress?.Report(totalRead);
        }
        // Ensure a final progress event is emitted at completion to avoid
        // leaving callers with a partial lastReported value when the last
        // chunk matches the buffer size exactly.
        if (totalRead == _length)
        {
            _progress?.Report(totalRead);
        }
    }
}
