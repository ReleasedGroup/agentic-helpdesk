using FluentAssertions;

namespace Helpdesk.Tests.Ui;

public class ThemeColorTests
{
    private static string FindUp(string startingDir, string relativePath)
    {
        var dir = startingDir;
        for (int i = 0; i < 12; i++)
        {
            var candidate = Path.Combine(dir, relativePath);
            if (File.Exists(candidate)) return candidate;
            var parent = Directory.GetParent(dir)?.FullName;
            if (string.IsNullOrEmpty(parent)) break;
            dir = parent;
        }
        throw new FileNotFoundException($"Could not find '{relativePath}' starting from '{startingDir}'.");
    }

    [Fact]
    public void Compiled_css_uses_purple_for_indigo_and_sky()
    {
        // Arrange: locate compiled app.css produced during build
        var serverAsm = typeof(Helpdesk.Server.Components.App).Assembly.Location;
        var start = Path.GetDirectoryName(serverAsm)!;
        var appCss = FindUp(start, Path.Combine("src", "Server", "wwwroot", "app.css"));

        // Act
        var css = File.ReadAllText(appCss);

        // Assert: Tailwind encodes colors as rgb() with opacity vars
        // indigo-600 -> rgb(147 51 234)  (#9333ea)
        css.Should().Contain(".bg-indigo-600");
        css.Should().Contain("rgb(147 51 234");

        // sky-700 (overridden to purple scale) -> rgb(126 34 206) (#7e22ce)
        css.Should().Contain(".text-sky-700");
        css.Should().Contain("rgb(126 34 206");
    }
}

