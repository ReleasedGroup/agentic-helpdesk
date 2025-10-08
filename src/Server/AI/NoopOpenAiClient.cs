using System.Text.Json.Nodes;

namespace Helpdesk.Server.AI;

public sealed class NoopOpenAiClient(ILogger<NoopOpenAiClient> logger) : IOpenAiClient
{
    private readonly ILogger<NoopOpenAiClient> _logger = logger;

    public Task<JsonObject> ChatAsync(JsonObject request, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("OpenAI client not configured; returning empty response");
        var obj = new JsonObject
        {
            ["choices"] = new JsonArray()
        };
        return Task.FromResult(obj);
    }
}

