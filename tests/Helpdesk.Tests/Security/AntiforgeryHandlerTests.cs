using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Helpdesk.Server.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Helpdesk.Tests.Security;

public class AntiforgeryHandlerTests
{
    private sealed class StubAntiforgery : IAntiforgery
    {
        public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext)
            => new("REQ_TOKEN", "COOKIE_TOKEN", "__RequestVerificationToken", "RequestVerificationToken");

        // Unused members
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => GetAndStoreTokens(httpContext);
        public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(true);
        public Task ValidateRequestAsync(HttpContext httpContext) => Task.CompletedTask;
        public string? NewCookieToken() => "COOKIE_TOKEN";
        public string? NewToken() => "REQ_TOKEN";
        public void SetCookieTokenAndHeader(HttpContext httpContext) { }
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext, AntiforgeryTokenSet? oldTokenSet) => GetAndStoreTokens(httpContext);
    }

    private sealed class CaptureHandler : DelegatingHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    [Fact]
    public async Task Handler_Attaches_Header_And_Cookie_For_Unsafe_Methods()
    {
        var antiforgery = new StubAntiforgery();
        var httpContext = new DefaultHttpContext();
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var options = Options.Create(new AntiforgeryOptions
        {
            HeaderName = "RequestVerificationToken",
            Cookie = { Name = "X-CSRF" }
        });

        var capture = new CaptureHandler();
        var handler = new AntiforgeryHandler(antiforgery, accessor, options)
        {
            InnerHandler = capture
        };

        var client = new HttpClient(handler);
        var resp = await client.PostAsync("http://localhost/auth/login", new StringContent("{}"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Verify header token
        capture.LastRequest!.Headers.TryGetValues("RequestVerificationToken", out var hdr).Should().BeTrue();
        hdr!.Should().ContainSingle().Which.Should().Be("REQ_TOKEN");

        // Verify cookie is appended
        capture.LastRequest.Headers.TryGetValues("Cookie", out var cookieHdr).Should().BeTrue();
        cookieHdr!.Should().ContainSingle().Which.Should().Contain("X-CSRF=COOKIE_TOKEN");
    }

    [Fact]
    public async Task Handler_Attempts_Token_Fetch_For_Api_Endpoints_When_No_HttpContext()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAntiforgery();
        await using var provider = services.BuildServiceProvider();
        var antiforgery = provider.GetRequiredService<IAntiforgery>();
        var options = provider.GetRequiredService<IOptions<AntiforgeryOptions>>();

        var accessor = new HttpContextAccessor();
        var factory = new RecordingHttpClientFactory();
        var handler = new AntiforgeryHandler(antiforgery, accessor, options, factory)
        {
            InnerHandler = new CaptureHandler()
        };

        var client = new HttpClient(handler);
        var resp = await client.PostAsync("https://example.com/api/public/tickets", new StringContent("{}"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Without an HttpContext, the handler now falls back to fetching
        // a token even for API endpoints to avoid CSRF validation failures.
        factory.CreateClientCalls.Should().Be(1);
    }

    private sealed class RecordingHttpClientFactory : IHttpClientFactory
    {
        public int CreateClientCalls { get; private set; }

        public HttpClient CreateClient(string name)
        {
            CreateClientCalls++;
            throw new InvalidOperationException("Token fetch should not be attempted for API calls.");
        }
    }
}
