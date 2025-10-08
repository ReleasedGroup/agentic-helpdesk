using System.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Tests.Configuration;

public class ObservabilityTests
{
    [Fact]
    public async Task App_starts_and_health_ok_when_AzureMonitor_enabled()
    {
        var old = Environment.GetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING");
        try
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", "InstrumentationKey=00000000-0000-0000-0000-000000000000");
            using var factory = new OTelFactory(enabled: true);
            using var client = factory.CreateClient();
            var resp = await client.GetAsync("/healthz/live");
            resp.IsSuccessStatusCode.Should().BeTrue();
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", old);
        }
    }

    [Fact]
    public async Task App_starts_and_health_ok_when_AzureMonitor_disabled()
    {
        var old = Environment.GetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING");
        try
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", null);
            using var factory = new OTelFactory(enabled: false);
            using var client = factory.CreateClient();
            var resp = await client.GetAsync("/healthz/live");
            resp.IsSuccessStatusCode.Should().BeTrue();
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", old);
        }
    }

    [Fact]
    public void DI_contains_marker_when_enabled()
    {
        var old = Environment.GetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING");
        try
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", "InstrumentationKey=00000000-0000-0000-0000-000000000000");
            using var factory = new OTelFactory(enabled: true);
            using var scope = factory.Services.CreateScope();
            var marker = scope.ServiceProvider.GetService<Helpdesk.Server.Observability.IAzureMonitorTelemetry>();
            marker.Should().NotBeNull();
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", old);
        }
    }

    [Fact]
    public void DI_does_not_contain_marker_when_disabled()
    {
        var old = Environment.GetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING");
        try
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", null);
            using var factory = new OTelFactory(enabled: false);
            using var scope = factory.Services.CreateScope();
            var marker = scope.ServiceProvider.GetService<Helpdesk.Server.Observability.IAzureMonitorTelemetry>();
            marker.Should().BeNull();
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING", old);
        }
    }

    private sealed class OTelFactory(bool enabled) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((ctx, cfg) =>
            {
                var settings = new Dictionary<string, string?>
                {
                    ["DisableStartupMigrations"] = "true"
                };

                if (enabled)
                {
                    // Either key enables Azure Monitor OpenTelemetry wiring
                    settings["APPLICATIONINSIGHTS_CONNECTION_STRING"] = "InstrumentationKey=00000000-0000-0000-0000-000000000000";
                }

                cfg.AddInMemoryCollection(settings);
            });
        }
    }
}
