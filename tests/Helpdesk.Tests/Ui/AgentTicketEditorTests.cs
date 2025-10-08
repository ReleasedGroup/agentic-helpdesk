using System.IO;
using FluentAssertions;
using Xunit;

namespace Helpdesk.Tests.Ui;

public class AgentTicketEditorTests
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

    private static string GetRepoRoot()
    {
        var serverAsm = typeof(Helpdesk.Server.Components.App).Assembly.Location;
        var start = Path.GetDirectoryName(serverAsm)!;
        var slnPath = FindUp(start, "ai-helpdesk.sln");
        return Path.GetDirectoryName(slnPath)!;
    }

    [Fact]
    public void Agent_Ticket_Page_Uses_Markdown_Editor_For_Message()
    {
        var repoRoot = GetRepoRoot();
        var path = Path.Combine(repoRoot, "src", "Server", "Components", "Pages", "Agent", "Ticket.razor");
        File.Exists(path).Should().BeTrue("the Agent Ticket page must exist at the expected path");

        var contents = File.ReadAllText(path);
        contents.Should().Contain("MarkdownEditor", "ticket message composer should use the Markdown editor like the public ticket form");
    }

    [Fact]
    public void Post_Message_Button_Disabled_When_Empty()
    {
        var repoRoot = GetRepoRoot();
        var path = Path.Combine(repoRoot, "src", "Server", "Components", "Pages", "Agent", "Ticket.razor");
        File.Exists(path).Should().BeTrue();

        var contents = File.ReadAllText(path);
        contents.Should().Contain("disabled=\"@string.IsNullOrWhiteSpace(NewMessage)\"",
            "the Post Message button should be disabled when message is empty");
    }

    [Fact]
    public void Timeline_Shows_AI_And_Internal_Badges()
    {
        var repoRoot = GetRepoRoot();
        var path = Path.Combine(repoRoot, "src", "Server", "Components", "Pages", "Agent", "Ticket.razor");
        File.Exists(path).Should().BeTrue();

        var contents = File.ReadAllText(path);
        contents.Should().Contain("title=\"AI Agent\"",
            "AI-authored messages should be visually labeled with an AI badge");
        contents.Should().Contain("title=\"Internal note\"",
            "Private/internal messages should be visually labeled with an Internal badge");
    }
}
