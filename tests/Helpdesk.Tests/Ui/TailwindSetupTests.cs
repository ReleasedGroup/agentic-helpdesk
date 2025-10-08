using System.Text.Json;
using FluentAssertions;

namespace Helpdesk.Tests.Ui;

public class TailwindSetupTests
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
    public void package_json_contains_build_and_watch_scripts()
    {
        var serverAsm = typeof(Helpdesk.Server.Components.App).Assembly.Location;
        var start = Path.GetDirectoryName(serverAsm)!;
        var pkg = FindUp(start, "package.json");
        File.Exists(pkg).Should().BeTrue();

        using var doc = JsonDocument.Parse(File.ReadAllText(pkg));
        doc.RootElement.TryGetProperty("scripts", out var scripts).Should().BeTrue();
        scripts.TryGetProperty("build:css", out var build).Should().BeTrue();
        scripts.TryGetProperty("watch:css", out var watch).Should().BeTrue();
        (build.GetString() ?? string.Empty).Should().Contain("postcss");
        (watch.GetString() ?? string.Empty).Should().Contain("postcss");
    }

    [Fact]
    public void tailwind_and_postcss_config_exist()
    {
        var serverAsm = typeof(Helpdesk.Server.Components.App).Assembly.Location;
        var start = Path.GetDirectoryName(serverAsm)!;
        var tailwindConfigPath = FindUp(start, "tailwind.config.cjs");
        var postcssConfigPath = FindUp(start, "postcss.config.cjs");
        File.Exists(tailwindConfigPath).Should().BeTrue();
        File.Exists(postcssConfigPath).Should().BeTrue();
        var root = Path.GetDirectoryName(tailwindConfigPath)!; // repo root
        var styles = Path.Combine(root, "src", "Server", "Styles", "app.css");
        File.Exists(styles).Should().BeTrue();
    }
}
