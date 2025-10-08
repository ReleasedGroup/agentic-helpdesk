using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Helpdesk.Server.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Helpdesk.Tests.AI;

public class OpenAiClientTests
{
    [Fact]
    public async Task Removes_temperature_and_applies_model_default()
    {
        // Arrange
        var capturedBody = string.Empty;
        var handler = new DelegateHandler(async (request, ct) =>
        {
            capturedBody = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"choices\":[]}", Encoding.UTF8, "application/json")
            };
        });

        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.openai.com/v1/")
        };
        var options = Options.Create(new AiOptions
        {
            ApiKey = "sk-test",
            Model = "gpt-test-xyz",
            Timeout = TimeSpan.FromSeconds(5)
        });
        var client = new OpenAiClient(http, NullLogger<OpenAiClient>.Instance, options);

        var req = new JsonObject
        {
            ["messages"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["content"] = "hi"
            }),
            ["temperature"] = 0.9
        };

        // Act
        var result = await client.ChatAsync(req);

        // Assert
        result.Should().NotBeNull();
        capturedBody.Should().NotBeNullOrWhiteSpace();

        var sent = JsonNode.Parse(capturedBody)!.AsObject();
        sent["model"]!.ToString().Should().Be("gpt-test-xyz");
        sent.ContainsKey("temperature").Should().BeFalse();
    }

    [Fact]
    public async Task Retries_on_transient_http_error_then_succeeds()
    {
        // Arrange
        var attempts = 0;
        var handler = new DelegateHandler((_, ct) =>
        {
            attempts++;
            if (attempts == 1)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent("{\"error\":\"boom\"}", Encoding.UTF8, "application/json")
                });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"choices\":[]}", Encoding.UTF8, "application/json")
            });
        });

        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.openai.com/v1/"),
            Timeout = TimeSpan.FromSeconds(5)
        };
        var options = Options.Create(new AiOptions { ApiKey = "sk-test" });
        var client = new OpenAiClient(http, NullLogger<OpenAiClient>.Instance, options);

        var req = new JsonObject { ["messages"] = new JsonArray() };

        // Act
        var result = await client.ChatAsync(req);

        // Assert
        result.Should().NotBeNull();
        attempts.Should().Be(2);
    }

    [Fact]
    public async Task Retries_on_timeout_then_succeeds()
    {
        // Arrange
        var attempts = 0;
        var handler = new DelegateHandler(async (_, ct) =>
        {
            attempts++;
            if (attempts == 1)
            {
                // Simulate slow backend causing HttpClient timeout
                await Task.Delay(TimeSpan.FromMilliseconds(200), ct);
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"choices\":[]}", Encoding.UTF8, "application/json")
            };
        });

        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.openai.com/v1/"),
            Timeout = TimeSpan.FromMilliseconds(50)
        };
        var options = Options.Create(new AiOptions { ApiKey = "sk-test" });
        var client = new OpenAiClient(http, NullLogger<OpenAiClient>.Instance, options);

        var req = new JsonObject { ["messages"] = new JsonArray() };

        // Act
        var result = await client.ChatAsync(req);

        // Assert
        result.Should().NotBeNull();
        attempts.Should().BeGreaterThanOrEqualTo(2);
    }

    private sealed class DelegateHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _handler(request, cancellationToken);
    }
}
