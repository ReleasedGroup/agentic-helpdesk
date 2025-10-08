using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Server.Storage;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Configuration;

public class BlobConfigTests
{
    [Fact]
    public void Uses_Local_Storage_When_No_Blob_Config()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true"
        });
        using var scope = factory.Services.CreateScope();
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
        storage.Should().BeOfType<LocalFileAttachmentStorage>();
    }

    [Fact]
    public void Uses_Blob_Storage_With_ConnectionString()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true",
            ["Storage:Blob:ConnectionString"] = "UseDevelopmentStorage=true;",
            ["Storage__Blob__ConnectionString"] = "UseDevelopmentStorage=true;",
            ["Storage:Blob:CreateContainer"] = "false",
            ["Storage__Blob__CreateContainer"] = "false"
        });
        using var scope = factory.Services.CreateScope();
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        cfg["Storage:Blob:ConnectionString"].Should().NotBeNullOrEmpty();
        var holder = scope.ServiceProvider.GetService<Helpdesk.Server.Storage.OptionalBlobServiceClient>();
        holder.Should().NotBeNull();
        holder!.Client.Should().NotBeNull("BlobServiceClient should be registered when ConnectionString is set");
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
        storage.Should().BeOfType<AzureBlobAttachmentStorage>();
    }

    [Fact]
    public void Uses_Blob_Storage_With_SasToken_And_ServiceUri()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true",
            ["Storage:Blob:ServiceUri"] = "https://example.blob.core.windows.net",
            ["Storage:Blob:SasToken"] = "sv=fake&sig=fake",
            ["Storage:Blob:CreateContainer"] = "false",
            ["Storage__Blob__ServiceUri"] = "https://example.blob.core.windows.net",
            ["Storage__Blob__SasToken"] = "sv=fake&sig=fake",
            ["Storage__Blob__CreateContainer"] = "false"
        });
        using var scope = factory.Services.CreateScope();
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        cfg["Storage:Blob:ServiceUri"].Should().NotBeNullOrEmpty();
        cfg["Storage:Blob:SasToken"].Should().NotBeNullOrEmpty();
        var holder = scope.ServiceProvider.GetService<Helpdesk.Server.Storage.OptionalBlobServiceClient>();
        holder.Should().NotBeNull();
        holder!.Client.Should().NotBeNull("BlobServiceClient should be registered when SAS + ServiceUri is set");
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
        storage.Should().BeOfType<AzureBlobAttachmentStorage>();
    }

    [Fact]
    public void Uses_Blob_Storage_With_ManagedIdentity()
    {
        using var factory = new TestFactory(new Dictionary<string, string?>
        {
            ["DisableStartupMigrations"] = "true",
            ["Storage:Blob:ServiceUri"] = "https://example.blob.core.windows.net",
            ["Storage:Blob:UseManagedIdentity"] = "true",
            ["Storage:Blob:CreateContainer"] = "false",
            ["Storage__Blob__ServiceUri"] = "https://example.blob.core.windows.net",
            ["Storage__Blob__UseManagedIdentity"] = "true",
            ["Storage__Blob__CreateContainer"] = "false"
        });
        using var scope = factory.Services.CreateScope();
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        cfg["Storage:Blob:ServiceUri"].Should().NotBeNullOrEmpty();
        cfg.GetValue<bool>("Storage:Blob:UseManagedIdentity").Should().BeTrue();
        var holder = scope.ServiceProvider.GetService<Helpdesk.Server.Storage.OptionalBlobServiceClient>();
        holder.Should().NotBeNull();
        holder!.Client.Should().NotBeNull("BlobServiceClient should be registered when MSI + ServiceUri is set");
        var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
        storage.Should().BeOfType<AzureBlobAttachmentStorage>();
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
