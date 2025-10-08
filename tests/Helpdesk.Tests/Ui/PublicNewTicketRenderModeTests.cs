using System.IO;
using FluentAssertions;
using Xunit;

namespace Helpdesk.Tests.Ui;

public class PublicNewTicketRenderModeTests
{
    private static string FindUp(string startingDir, string fileName)
    {
        var dir = startingDir;
        for (int i = 0; i < 12; i++)
        {
            var candidate = Path.Combine(dir, fileName);
            if (File.Exists(candidate)) return candidate;
            var parent = Directory.GetParent(dir)?.FullName;
            if (string.IsNullOrEmpty(parent)) break;
            dir = parent;
        }
        throw new FileNotFoundException($"Could not find '{fileName}' starting from '{startingDir}'.");
    }

    [Fact]
    public void NewTicketPage_ShouldDeclareInteractiveServerRenderMode()
    {
        // Locate repo root using the server assembly as an anchor
        var serverAsm = typeof(Helpdesk.Server.Components.App).Assembly.Location;
        var start = Path.GetDirectoryName(serverAsm)!;
        var slnPath = FindUp(start, "ai-helpdesk.sln");
        var repoRoot = Path.GetDirectoryName(slnPath)!;

        var path = Path.Combine(repoRoot, "src", "Server", "Components", "Pages", "Public", "NewTicket.razor");
        File.Exists(path).Should().BeTrue("the NewTicket page must exist at the expected path");

        var contents = File.ReadAllText(path);
        contents.Should().Contain("@rendermode InteractiveServer",
            "the public New Ticket page must be interactive so the Submit button works");
    }
}
