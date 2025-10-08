using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Helpdesk.Tests.Configuration;

public class ConfigurationTests
{
    [Fact]
    public async Task DataProtection_Directory_Is_Created_When_Configured()
    {
        var dpDir = Path.Combine(Path.GetTempPath(), $"hd-dp-{Guid.NewGuid()}");
        try
        {
            using var factory = new DpFactory(dpDir);
            using var client = factory.CreateClient();
            var resp = await client.GetAsync("/healthz/live");
            resp.EnsureSuccessStatusCode();
            Directory.Exists(dpDir).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(dpDir)) Directory.Delete(dpDir, recursive: true);
        }
    }

    [Fact]
    public async Task RateLimiting_Settings_Are_Applied_From_Configuration()
    {
        using var factory = new RateLimitFactory(permitLimit: 2);
        using var client = factory.CreateClient();

        // Seed an account with domain mapping
        Guid accountId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.CustomerAccounts.Add(new CustomerAccount { Name = "Acme", ExternalRef = "acme.com" });
            db.SaveChanges();
            accountId = db.CustomerAccounts.Select(a => a.Id).First();
        }

        var req = new PublicTicketCreateRequest("user@acme.com", "Rate limit config test", "Body");

        var r1 = await client.PostAsJsonAsync("/api/public/tickets", req);
        r1.StatusCode.Should().Be(HttpStatusCode.Created);
        var r2 = await client.PostAsJsonAsync("/api/public/tickets", req);
        r2.StatusCode.Should().Be(HttpStatusCode.Created);
        var r3 = await client.PostAsJsonAsync("/api/public/tickets", req);
        r3.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private sealed class DpFactory(string dir) : WebApplicationFactory<Program>
    {
        private readonly string _dbPath = $"./test-helpdesk-{Guid.NewGuid()}.db";
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            // Also set as a host setting to ensure minimal API reads it during builder configuration
            builder.UseSetting("DataProtection:Directory", dir);
            builder.ConfigureAppConfiguration((ctx, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DataProtection:Directory"] = dir,
                    ["DisableStartupMigrations"] = "true"
                });
            });
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
                if (descriptor is not null) services.Remove(descriptor);
                services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={_dbPath}"));
                using var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.Database.EnsureDeleted();
                db.Database.Migrate();
            });
        }
    }

    private sealed class RateLimitFactory(int permitLimit) : WebApplicationFactory<Program>
    {
        private readonly string _dbPath = $"./test-helpdesk-{Guid.NewGuid()}.db";
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((ctx, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:PublicTickets:PermitLimit"] = permitLimit.ToString(),
                    ["DisableStartupMigrations"] = "true"
                });
            });
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
                if (descriptor is not null) services.Remove(descriptor);
                services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={_dbPath}"));
                using var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.Database.EnsureDeleted();
                db.Database.Migrate();
            });
        }
    }
}
