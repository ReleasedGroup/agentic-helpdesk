using System.Linq;
using FluentAssertions;
using Helpdesk.Server.AI;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Helpdesk.Tests.Configuration;

public class AiFeatureFlagTests
{
    [Fact]
    public void Triage_worker_not_registered_when_AI_disabled()
    {
        var old = Environment.GetEnvironmentVariable("AI__Enabled");
        try
        {
            Environment.SetEnvironmentVariable("AI__Enabled", "false");
            using var factory = new AiFlagFactory(aiEnabled: false);
            using var scope = factory.Services.CreateScope();
            var hosted = scope.ServiceProvider.GetServices<IHostedService>();
            hosted.OfType<AiTriageWorker>().Should().BeEmpty();
        }
        finally
        {
            Environment.SetEnvironmentVariable("AI__Enabled", old);
        }
    }

    [Fact]
    public void Triage_worker_registered_when_AI_enabled()
    {
        var old = Environment.GetEnvironmentVariable("AI__Enabled");
        try
        {
            Environment.SetEnvironmentVariable("AI__Enabled", "true");
            using var factory = new AiFlagFactory(aiEnabled: true);
            using var scope = factory.Services.CreateScope();
            var hosted = scope.ServiceProvider.GetServices<IHostedService>();
            hosted.OfType<AiTriageWorker>().Should().NotBeEmpty();
        }
        finally
        {
            Environment.SetEnvironmentVariable("AI__Enabled", old);
        }
    }

    private sealed class AiFlagFactory(bool aiEnabled) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((ctx, cfg) =>
            {
                var settings = new Dictionary<string, string?>
                {
                    ["DisableStartupMigrations"] = "true",
                    ["AI:Enabled"] = aiEnabled ? "true" : "false",
                };
                cfg.AddInMemoryCollection(settings);
            });
        }
    }
}

