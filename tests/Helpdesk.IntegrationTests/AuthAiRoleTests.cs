using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.IntegrationTests;

public class AuthAiRoleTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AuthAiRoleTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task AI_User_Cannot_Login_Via_Normal_Flow()
    {
        // Arrange: create an AI user with a valid password
        var email = $"ai-{Guid.NewGuid():N}@example.com";
        const string password = "Ai!Pass12345";

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = sp.GetRequiredService<RoleManager<ApplicationRole>>();

            if (!await roleManager.RoleExistsAsync(Helpdesk.Shared.Auth.AppRoles.AI))
                await roleManager.CreateAsync(new ApplicationRole { Name = Helpdesk.Shared.Auth.AppRoles.AI });

            var user = new ApplicationUser { Email = email, UserName = email, EmailConfirmed = true };
            var res = await userManager.CreateAsync(user, password);
            res.Succeeded.Should().BeTrue();
            (await userManager.AddToRoleAsync(user, Helpdesk.Shared.Auth.AppRoles.AI)).Succeeded.Should().BeTrue();
        }

        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var form = new List<KeyValuePair<string?, string?>>
        {
            new("email", email),
            new("password", password),
            new("rememberMe", "true"),
            new("returnUrl", "/")
        };
        var content = new FormUrlEncodedContent(form!);

        // Act
        var resp = await client.PostAsync("/auth/login", content);

        // Assert: redirected to login with error (blocked)
        resp.StatusCode.Should().Be(HttpStatusCode.Redirect);
        resp.Headers.Location!.ToString().Should().Be("/login?e=1");
    }
}

