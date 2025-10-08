using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Shared.Contracts;

namespace Helpdesk.Tests.Api;

public class SettingsApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public SettingsApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Create_List_Delete_Settings()
    {
        using var client = _factory.CreateClient();

        // Initially empty
        var initial = await client.GetFromJsonAsync<List<SettingSummary>>("/api/settings");
        initial.Should().NotBeNull();
        initial!.Should().BeEmpty();

        // Create a setting
        var req = new SettingSetRequest("OpenAI:ApiKey", "sk-test-123");
        var resp = await client.PostAsJsonAsync("/api/settings", req);
        resp.EnsureSuccessStatusCode();

        var list = await client.GetFromJsonAsync<List<SettingSummary>>("/api/settings");
        list.Should().NotBeNull();
        list!.Select(x => x.Key).Should().Contain("OpenAI:ApiKey");

        // Update same key should not create duplicate
        var resp2 = await client.PostAsJsonAsync("/api/settings", new SettingSetRequest("OpenAI:ApiKey", "sk-updated"));
        resp2.EnsureSuccessStatusCode();
        var list2 = await client.GetFromJsonAsync<List<SettingSummary>>("/api/settings");
        list2!.Count(s => s.Key == "OpenAI:ApiKey").Should().Be(1);

        // Delete
        var del = await client.DeleteAsync($"/api/settings/{Uri.EscapeDataString("OpenAI:ApiKey")}");
        del.EnsureSuccessStatusCode();
        var afterDel = await client.GetFromJsonAsync<List<SettingSummary>>("/api/settings");
        afterDel!.Select(x => x.Key).Should().NotContain("OpenAI:ApiKey");
    }
}

