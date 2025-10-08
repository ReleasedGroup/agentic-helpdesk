using System.Text.Json.Nodes;

namespace Helpdesk.Server.AI;

public interface IOpenAiClient
{
    // Sends a chat completion request. The request object is an arbitrary JSON payload
    // to keep the surface area small and allow future extension without breaking changes.
    // Returns the raw JSON response for callers to interpret.
    Task<JsonObject> ChatAsync(JsonObject request, CancellationToken cancellationToken = default);
}

