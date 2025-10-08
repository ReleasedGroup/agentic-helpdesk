using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class AttachmentApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public AttachmentApiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Upload_And_List_Attachments()
    {
        using var client = _factory.CreateClient();

        // Seed account and ticket
        Guid accountId;
        Guid ticketId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = db.CustomerAccounts.FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Globex" }).Entity;
            await db.SaveChangesAsync();
            accountId = acc.Id;

            var t = new Ticket { CustomerAccountId = accountId, Number = 1, Title = "Test ticket" };
            db.Tickets.Add(t);
            await db.SaveChangesAsync();
            ticketId = t.Id;
        }

        // Prepare multipart form with a tiny text file
        var content = new MultipartFormDataContent();
        content.Add(new StringContent(accountId.ToString()), name: "customerAccountId");
        var fileBytes = System.Text.Encoding.UTF8.GetBytes("hello world");
        var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("text/plain");
        content.Add(fileContent, name: "file", fileName: "hello.txt");

        var resp = await client.PostAsync($"/api/tickets/{ticketId}/attachments", content);
        resp.EnsureSuccessStatusCode();
        var dto = await resp.Content.ReadFromJsonAsync<AttachmentDto>();
        dto.Should().NotBeNull();
        var dto2 = dto ?? throw new Exception("AttachmentDto was null");
        dto2.TicketId.Should().Be(ticketId);
        dto2.CustomerAccountId.Should().Be(accountId);
        dto2.FileName.Should().Be("hello.txt");
        dto2.Size.Should().Be(11);

        // List should include the uploaded attachment
        var list = await client.GetFromJsonAsync<List<AttachmentDto>>($"/api/tickets/{ticketId}/attachments?customerAccountId={accountId}");
        list.Should().NotBeNull();
        var list2 = list ?? throw new Exception("List null");
        list2.Should().ContainSingle();
        list2[0].Id.Should().Be(dto2.Id);
    }
}
