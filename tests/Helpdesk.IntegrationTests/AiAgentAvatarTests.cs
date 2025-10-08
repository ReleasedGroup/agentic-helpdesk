using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.IntegrationTests;

public class AiAgentAvatarTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    public AiAgentAvatarTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Uploading_Png_Avatar_Succeeds_And_Persists_Url()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true
        });

        var email = $"ai_{Guid.NewGuid():N}@example.com";
        var create = await client.PostAsJsonAsync("/api/ai/agents", new Helpdesk.Shared.Contracts.AiAgentCreateRequest(email, "Avatar Bot", "Test avatar agent", null, null, null, null));
        create.EnsureSuccessStatusCode();
        var agent = await create.Content.ReadFromJsonAsync<Helpdesk.Shared.Contracts.AiAgentSummary>();
        agent.Should().NotBeNull();

        // Prepare a small fake PNG payload (header bytes suffice for validation through content type/extension checks)
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "avatar.png");

        var upload = await client.PostAsync($"/api/ai/agents/{agent!.Id}/avatar", form);
        upload.EnsureSuccessStatusCode();
        var result = await upload.Content.ReadFromJsonAsync<Helpdesk.Shared.Contracts.AiAgentAvatarUploadResponse>();
        result.Should().NotBeNull();
        result!.AvatarImageUrl.Should().NotBeNullOrWhiteSpace();

        // Verify DB persisted the URL
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var profile = await db.AiAgentProfiles.AsNoTracking().FirstAsync(p => p.Id == agent.Id);
        profile.AvatarImageUrl.Should().Be(result.AvatarImageUrl);
    }

    [Fact]
    public async Task Uploading_Disallowed_ContentType_Is_Rejected()
    {
        using var client = _factory.CreateClient();
        var email = $"ai_{Guid.NewGuid():N}@example.com";
        var create = await client.PostAsJsonAsync("/api/ai/agents", new Helpdesk.Shared.Contracts.AiAgentCreateRequest(email, "Avatar Bot", null, null, null, null, null));
        create.EnsureSuccessStatusCode();
        var agent = await create.Content.ReadFromJsonAsync<Helpdesk.Shared.Contracts.AiAgentSummary>();
        agent.Should().NotBeNull();

        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(new byte[] { 1, 2, 3, 4 });
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "not-image.pdf");

        var upload = await client.PostAsync($"/api/ai/agents/{agent!.Id}/avatar", form);
        upload.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
        var payload = await upload.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        payload!.Title.Should().Be("One or more validation errors occurred.");
    }
}
