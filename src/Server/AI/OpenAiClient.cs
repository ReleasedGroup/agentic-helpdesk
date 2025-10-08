using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Helpdesk.Server.AI;

public sealed class OpenAiClient(HttpClient http, ILogger<OpenAiClient> logger, IOptions<AiOptions> options) : IOpenAiClient
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http = http;
    private readonly ILogger<OpenAiClient> _logger = logger;
    private readonly AiOptions _options = options.Value;

    public async Task<JsonObject> ChatAsync(JsonObject request, CancellationToken cancellationToken = default)
    {
        // Apply defaults without mutating caller's object
        var req = new JsonObject();
        foreach (var kv in request)
        {
            req[kv.Key] = kv.Value?.DeepClone();
        }
        req["model"] ??= _options.Model;
        // Remove unsupported temperature parameter to ensure compatibility with newer models (e.g., GPT‑5)
        if (req.ContainsKey("temperature"))
        {
            req.Remove("temperature");
        }

        // Prepare request payload once; create a new HttpRequestMessage per attempt
        var payloadJson = JsonSerializer.Serialize(req, JsonOpts);

        // Minimal structured log — do not log prompts/PII
        var model = (string?)req["model"] ?? _options.Model;
        using var scope = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["ai.model"] = model,
        });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var reqSize = Encoding.UTF8.GetByteCount(payloadJson);
        _logger.LogInformation("OpenAI chat request starting (model={Model}, req_bytes={ReqBytes})", model, reqSize);

        // Lightweight retry with exponential backoff on transient errors
        var attempt = 0;
        var delay = TimeSpan.FromMilliseconds(200);
        while (true)
        {
            attempt++;
            try
            {
                using var msg = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
                {
                    Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
                };
                using var resp = await _http.SendAsync(msg, cancellationToken);
                var payload = await resp.Content.ReadAsStringAsync(cancellationToken);
                if (!resp.IsSuccessStatusCode)
                {
                    _logger.LogWarning("OpenAI non-success status {StatusCode} (attempt {Attempt})", (int)resp.StatusCode, attempt);
                    ThrowForStatus(resp, payload);
                }
                var doc = JsonNode.Parse(payload) as JsonObject ?? new JsonObject();
                var respBytes = Encoding.UTF8.GetByteCount(payload);
                sw.Stop();
                _logger.LogInformation(
                    "OpenAI chat request completed successfully (status={Status}, resp_bytes={RespBytes}, duration_ms={DurationMs})",
                    (int)resp.StatusCode,
                    respBytes,
                    sw.ElapsedMilliseconds);
                return doc;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < 3)
            {
                _logger.LogWarning("OpenAI request timed out (attempt {Attempt}), retrying after {Delay}ms", attempt, delay.TotalMilliseconds);
            }
            catch (HttpRequestException ex) when (attempt < 3)
            {
                _logger.LogWarning(ex, "OpenAI HTTP error (attempt {Attempt}), retrying after {Delay}ms", attempt, delay.TotalMilliseconds);
            }

            await Task.Delay(delay, cancellationToken);
            delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 2000));
        }
    }

    private static void ThrowForStatus(HttpResponseMessage resp, string body)
    {
        var msg = $"OpenAI API returned {(int)resp.StatusCode} {resp.ReasonPhrase}: {Truncate(body, 500)}";
        throw new HttpRequestException(msg, null, resp.StatusCode);
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..max];
}
