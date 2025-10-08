using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Shared.Contracts;

namespace Helpdesk.Tests.Api;

public class PublicAttachmentFlowTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public PublicAttachmentFlowTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Public_Create_Then_Upload_Attachment()
    {
        using var client = _factory.CreateClient();

        // Create public ticket
        var createReq = new PublicTicketCreateRequest("user@acme.com", "Attach screenshot", "Steps to reproduce");
        var createResp = await client.PostAsJsonAsync("/api/public/tickets", createReq);
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<PublicTicketCreateResponse>();
        created.Should().NotBeNull();

        // Upload a small PNG (fake content)
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 }; // PNG signature
        var content = new MultipartFormDataContent();
        content.Add(new StringContent(created!.CustomerAccountId.ToString()), name: "customerAccountId");
        var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        content.Add(fileContent, name: "file", fileName: "pasted.png");

        var resp = await client.PostAsync($"/api/tickets/{created.Id}/attachments", content);
        resp.EnsureSuccessStatusCode();

        // Verify listing shows 1 attachment
        var list = await client.GetFromJsonAsync<List<AttachmentDto>>($"/api/tickets/{created.Id}/attachments?customerAccountId={created.CustomerAccountId}");
        list.Should().NotBeNull();
        list!.Count.Should().Be(1);
        list[0].FileName.Should().Be("pasted.png");
        list[0].ContentType.Should().Be("image/png");
    }
}

