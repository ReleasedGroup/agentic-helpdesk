using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.IntegrationTests;

public class AiAgentSystemPromptTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AiAgentSystemPromptTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Update_SystemPrompt_And_Get_Detail_Works()
    {
        using var client = _factory.CreateClient();

        var email = $"ai_{Guid.NewGuid():N}@example.com";
        var createResp = await client.PostAsJsonAsync("/api/ai/agents", new Helpdesk.Shared.Contracts.AiAgentCreateRequest(email, "Prompt Bot", null, null, null, null, null));
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<Helpdesk.Shared.Contracts.AiAgentSummary>();
        created.Should().NotBeNull();

        var systemPrompt = "You are a helpful assistant. Answer concisely.";
        var updateReq = new Helpdesk.Shared.Contracts.AiAgentUpdateRequest(created!.Name, created.Description, created.IsEnabled, created.Provider, created.Model, systemPrompt);
        var updateResp = await client.PutAsJsonAsync($"/api/ai/agents/{created!.Id}", updateReq);
        updateResp.EnsureSuccessStatusCode();

        // Fetch detail and verify system prompt is present
        var detail = await client.GetFromJsonAsync<Helpdesk.Shared.Contracts.AiAgentDetail>($"/api/ai/agents/{created!.Id}");
        detail.Should().NotBeNull();
        detail!.SystemPrompt.Should().Be(systemPrompt);

        // Verify in database
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var profile = await db.AiAgentProfiles.AsNoTracking().FirstAsync(p => p.Id == created.Id);
        profile.SystemPrompt.Should().Be(systemPrompt);
    }
}

