using System.Net;
using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Helpdesk.Server.Security;

namespace Helpdesk.IntegrationTests;

public class HealthzLiveTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public HealthzLiveTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task GET_healthz_live_returns_200()
    {
        using var client = _factory.CreateClient();
        var resp = await client.GetAsync("/healthz/live");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

public class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = $"./it-helpdesk-{Guid.NewGuid()}.db";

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
            // Replace IAuditLogger with test double to capture audit events
            var auditDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IAuditLogger));
            if (auditDescriptor is not null) services.Remove(auditDescriptor);
            services.AddSingleton<IAuditLogger, TestAuditLogger>();

            var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
            if (descriptor is not null) services.Remove(descriptor);
            services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={_dbPath}"));

            using var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.EnsureDeleted();
            db.Database.Migrate();

            // Ensure roles and default admin exist for integration tests
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var requiredRoles = new[]
            {
                Helpdesk.Shared.Auth.AppRoles.Admin,
                Helpdesk.Shared.Auth.AppRoles.Agent,
                Helpdesk.Shared.Auth.AppRoles.Customer,
                Helpdesk.Shared.Auth.AppRoles.AI
            };
            foreach (var r in requiredRoles)
            {
                if (!roleManager.RoleExistsAsync(r).GetAwaiter().GetResult())
                {
                    roleManager.CreateAsync(new ApplicationRole { Name = r }).GetAwaiter().GetResult();
                }
            }

            var adminEmail = "admin@example.com";
            var adminPassword = "Admin!12345";
            var adminUser = userManager.FindByEmailAsync(adminEmail).GetAwaiter().GetResult();
            if (adminUser is null)
            {
                adminUser = new ApplicationUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
                var create = userManager.CreateAsync(adminUser, adminPassword).GetAwaiter().GetResult();
                if (!create.Succeeded)
                {
                    throw new InvalidOperationException("Failed to seed default admin user for integration tests.");
                }
            }
            if (!userManager.IsInRoleAsync(adminUser!, Helpdesk.Shared.Auth.AppRoles.Admin).GetAwaiter().GetResult())
            {
                userManager.AddToRoleAsync(adminUser!, Helpdesk.Shared.Auth.AppRoles.Admin).GetAwaiter().GetResult();
            }
        });
    }
}

public class TestAuditLogger : IAuditLogger
{
    public static System.Collections.Concurrent.ConcurrentQueue<string> Actions { get; private set; } = new();
    public static System.Collections.Concurrent.ConcurrentQueue<(string Action, object? Details)> Events { get; private set; } = new();

    public void Log(string action, object? details = null)
    {
        Actions.Enqueue(action);
        Events.Enqueue((action, details));
    }

    public static void Reset()
    {
        Actions = new();
        Events = new();
    }
}
