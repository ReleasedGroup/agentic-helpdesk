using FluentAssertions;
using Helpdesk.Server.AI;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Configuration;

public class OpenAiClientConfigTests
{
    [Fact]
    public void Registers_OpenAiClient_when_api_key_present()
    {
        var oldKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", "sk-test-123");
            Environment.SetEnvironmentVariable("AI__Model", "gpt-4o-mini");

            using var factory = new AiFactory();
            using var scope = factory.Services.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<IOpenAiClient>();
            client.Should().BeOfType<OpenAiClient>();

            var opts = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiOptions>>().Value;
            opts.ApiKey.Should().Be("sk-test-123");
            opts.Model.Should().Be("gpt-4o-mini");
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", oldKey);
            Environment.SetEnvironmentVariable("AI__Model", null);
        }
    }

    [Fact]
    public void Registers_Noop_when_no_api_key()
    {
        var oldKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
            using var factory = new AiFactory();
            using var scope = factory.Services.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<IOpenAiClient>();
            client.Should().BeOfType<NoopOpenAiClient>();
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", oldKey);
        }
    }

    private sealed class AiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((ctx, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DisableStartupMigrations"] = "true",
                });
            });
        }
    }
}
