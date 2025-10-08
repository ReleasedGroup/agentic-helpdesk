using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Auth;

public class IdentitySeedingTests
{
    [Fact]
    public async Task Seeds_Roles_And_Default_Admin()
    {
        var dbPath = $"./test-helpdesk-{Guid.NewGuid()}.db";
        await using var factory = new SeededFactory(dbPath);
        using var client = factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;

        var roleManager = sp.GetRequiredService<RoleManager<ApplicationRole>>();
        (await roleManager.RoleExistsAsync(Helpdesk.Shared.Auth.AppRoles.Admin)).Should().BeTrue();
        (await roleManager.RoleExistsAsync(Helpdesk.Shared.Auth.AppRoles.Agent)).Should().BeTrue();
        (await roleManager.RoleExistsAsync(Helpdesk.Shared.Auth.AppRoles.Customer)).Should().BeTrue();
        (await roleManager.RoleExistsAsync(Helpdesk.Shared.Auth.AppRoles.AI)).Should().BeTrue();

        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(SeededFactory.Email);
        user.Should().NotBeNull();
        (await userManager.IsInRoleAsync(user!, Helpdesk.Shared.Auth.AppRoles.Admin)).Should().BeTrue();
        user!.EmailConfirmed.Should().BeTrue();
    }

    private sealed class SeededFactory(string dbPath) : WebApplicationFactory<Program>
    {
        public const string Email = "admin@test.local";
        public const string Password = "Adm1n!Pass";

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:Default", $"DataSource={dbPath}");
            builder.UseSetting("Identity:RequireConfirmedEmail", "true");
            builder.UseSetting("Identity:DefaultAdmin:Email", Email);
            builder.UseSetting("Identity:DefaultAdmin:Password", Password);

            builder.ConfigureServices(services =>
            {
                using var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.Database.Migrate();
            });
        }
    }
}
