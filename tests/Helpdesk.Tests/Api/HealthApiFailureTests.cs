using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Helpdesk.Server.Data;

namespace Helpdesk.Tests.Api;

public class HealthApiFailureTests
{
    [Fact]
    public async Task Ready_endpoint_returns_503_when_db_unavailable()
    {
        using var factory = new FailingDbFactory();
        using var client = factory.CreateClient();
        var resp = await client.GetAsync("/healthz/ready");
        resp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    private sealed class FailingDbFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((ctx, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DisableStartupMigrations"] = "true"
                });
            });

            builder.ConfigureServices(services =>
            {
                // Replace DbContext with one configured to an invalid path that cannot be opened
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(Microsoft.EntityFrameworkCore.DbContextOptions<Helpdesk.Server.Data.ApplicationDbContext>));
                if (descriptor is not null) services.Remove(descriptor);

                services.AddDbContext<Helpdesk.Server.Data.ApplicationDbContext>(opt =>
                {
                    // Use a non-existent directory to force connection failure
                    opt.UseSqlite("DataSource=/proc/this/path/does/not/exist/healthcheck.db");
                });
            });
        }
    }
}
