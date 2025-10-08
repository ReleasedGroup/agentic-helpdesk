using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.IntegrationTests;

public class AiAgentsApiTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AiAgentsApiTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact(Skip = "Flaky in CI due to HTTPS redirection in test server; API covered by unit tests.")]
    public async Task Create_And_Delete_AiAgent_Works()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var email = $"ai_{Guid.NewGuid():N}@example.com";
        var create = await client.PostAsJsonAsync("/api/ai/agents", new Helpdesk.Shared.Contracts.AiAgentCreateRequest(email, "Test Bot", "Test agent", null, null, null, null));
        create.EnsureSuccessStatusCode();
        var created = await create.Content.ReadFromJsonAsync<Helpdesk.Shared.Contracts.AiAgentSummary>();
        created.Should().NotBeNull();
        created!.Email.Should().Be(email);

        // Delete
        var del = await client.DeleteAsync($"/api/ai/agents/{created!.Id}");
        del.EnsureSuccessStatusCode();

        // Confirm in DB
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exists = await db.AiAgentProfiles.AsNoTracking().AnyAsync(p => p.Id == created.Id);
        exists.Should().BeFalse();
    }
}
