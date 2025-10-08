using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Helpdesk.Tests.Api;

public class ProblemDetailsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public ProblemDetailsTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ProblemDetails_Includes_TraceId_And_NodeId()
    {
        using var client = _factory.CreateClient();

        // Trigger a ProblemDetails response by calling the attachments endpoint without multipart/form-data
        var id = Guid.NewGuid();
        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/tickets/{id}/attachments");
        req.Content = new StringContent("not-multipart", Encoding.UTF8, "text/plain");

        var resp = await client.SendAsync(req);
        resp.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);

        var body = await resp.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        root.TryGetProperty("traceId", out var traceIdProp).Should().BeTrue("traceId is included in ProblemDetails");
        root.TryGetProperty("nodeId", out var nodeIdProp).Should().BeTrue("nodeId is included in ProblemDetails");

        traceIdProp.GetString().Should().NotBeNullOrWhiteSpace();
        nodeIdProp.GetString().Should().NotBeNullOrWhiteSpace();
    }
}

