using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class AttachmentValidationTests
{
    [Fact]
    public async Task Rejects_Disallowed_ContentType_And_Extension()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true",
            ["Attachments:MaxFileSizeBytes"] = "10485760", // 10 MB
            ["Attachments:AllowedContentTypes:0"] = "text/plain",
            ["Attachments:AllowedExtensions:0"] = ".txt"
        });
        using var client = factory.CreateClient();

        // Seed account and ticket
        Guid accountId;
        Guid ticketId;
        using (var scope = factory.Services.CreateScope())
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

        // Prepare multipart form with a .bin file and octet-stream (not allowed)
        var content = new MultipartFormDataContent();
        content.Add(new StringContent(accountId.ToString()), name: "customerAccountId");
        var fileBytes = System.Text.Encoding.UTF8.GetBytes("abcdef");
        var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/octet-stream");
        content.Add(fileContent, name: "file", fileName: "malware.bin");

        var resp = await client.PostAsync($"/api/tickets/{ticketId}/attachments", content);
        resp.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Enforces_Max_File_Size_From_Config()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true",
            ["Attachments:MaxFileSizeBytes"] = "5", // 5 bytes
            ["Attachments:AllowedContentTypes:0"] = "text/plain",
            ["Attachments:AllowedExtensions:0"] = ".txt"
        });
        using var client = factory.CreateClient();

        // Seed account and ticket
        Guid accountId;
        Guid ticketId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = db.CustomerAccounts.FirstOrDefault() ?? db.CustomerAccounts.Add(new CustomerAccount { Name = "Acme" }).Entity;
            await db.SaveChangesAsync();
            accountId = acc.Id;

            var t = new Ticket { CustomerAccountId = accountId, Number = 1, Title = "Test ticket" };
            db.Tickets.Add(t);
            await db.SaveChangesAsync();
            ticketId = t.Id;
        }

        // Prepare multipart form with 6 bytes (exceeds 5) and allowed type/ext
        var content = new MultipartFormDataContent();
        content.Add(new StringContent(accountId.ToString()), name: "customerAccountId");
        var fileBytes = System.Text.Encoding.UTF8.GetBytes("abcdef"); // 6 bytes
        var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("text/plain");
        content.Add(fileContent, name: "file", fileName: "hello.txt");

        var resp = await client.PostAsync($"/api/tickets/{ticketId}/attachments", content);
        resp.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
    }

    private sealed class TestFactory(Dictionary<string, string?> cfg) : WebApplicationFactory<Program>
    {
        private readonly string _dbPath = $"./test-helpdesk-{Guid.NewGuid()}.db";
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((ctx, config) =>
            {
                config.AddInMemoryCollection(cfg);
            });
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
                if (descriptor is not null) services.Remove(descriptor);
                services.AddDbContext<ApplicationDbContext>(opt => opt.UseSqlite($"DataSource={_dbPath}"));
                using var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.Database.EnsureDeleted();
                db.Database.Migrate();
            });
        }
    }
}

