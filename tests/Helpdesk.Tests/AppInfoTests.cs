using FluentAssertions;
using Helpdesk.Shared;

namespace Helpdesk.Tests;

public class AppInfoTests
{
    [Fact]
    public void Name_Is_AI_Helpdesk()
    {
        AppInfo.Name.Should().Be("AI Helpdesk");
    }
}
