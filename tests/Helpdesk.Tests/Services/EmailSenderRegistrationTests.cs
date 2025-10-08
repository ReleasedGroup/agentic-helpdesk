using System.Net.Http;
using Helpdesk.Server.Notifications;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using Helpdesk.Server.Data;

namespace Helpdesk.Tests.Services;

public class EmailSenderRegistrationTests
{
    [Fact]
    public void Resolves_AcsEmailSender_When_Acs_Configured()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true",
            ["Email:ACS:ConnectionString"] = "endpoint=https://unit.communication.azure.com/;accesskey=dummy"
        });
        using var scope = factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        sender.Should().BeOfType<AcsEmailSender>();
    }

    [Fact]
    public void Resolves_SmtpEmailSender_When_Smtp_Configured_And_Acs_Not_Configured()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true",
            ["Email:Smtp:Host"] = "smtp.example.com"
        });
        using var scope = factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        sender.Should().BeOfType<SmtpEmailSender>();
    }

    [Fact]
    public void Resolves_NoopEmailSender_When_Neither_Configured()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true"
        });
        using var scope = factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        sender.Should().BeOfType<NoopEmailSender>();
    }

    private sealed class TestFactory(Dictionary<string, string?> settings) : WebApplicationFactory<Program>
    {
        private readonly string _dbPath = $"./test-helpdesk-{Guid.NewGuid()}.db";
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            // UseSetting ensures values are present during Program configuration
            foreach (var kvp in settings)
            {
                builder.UseSetting(kvp.Key, kvp.Value);
            }

            builder.ConfigureServices(services =>
            {
                // Replace DB with a test database to satisfy health checks and migrations, but disable startup migrations
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
                if (descriptor is not null) services.Remove(descriptor);
                services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={_dbPath}"));

                using var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.Database.EnsureCreated();
            });
        }
    }
}
