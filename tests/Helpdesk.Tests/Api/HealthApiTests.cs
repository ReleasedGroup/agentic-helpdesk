using System.Net;
using FluentAssertions;

namespace Helpdesk.Tests.Api;

public class HealthApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public HealthApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Live_endpoint_returns_200()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/healthz/live");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Ready_endpoint_returns_200_when_db_ok()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/healthz/ready");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

