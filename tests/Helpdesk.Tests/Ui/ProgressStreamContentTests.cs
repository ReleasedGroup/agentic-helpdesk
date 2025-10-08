using System;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using Helpdesk.Server.Components.Util;

namespace Helpdesk.Tests.Ui;

public class ProgressStreamContentTests
{
    [Fact]
    public async Task ReportsProgressUntilComplete()
    {
        var length = 128 * 1024; // 128 KB
        var sourceBytes = new byte[length];
        new Random(42).NextBytes(sourceBytes);
        await using var source = new MemoryStream(sourceBytes);

        long lastReported = 0;
        var progress = new Progress<long>(v => lastReported = v);

        using var content = new ProgressStreamContent(source, length, progress);
        await using var target = new MemoryStream();

        await content.CopyToAsync(target);

        lastReported.Should().Be(length);
        target.ToArray().Should().BeEquivalentTo(sourceBytes);
    }
}

