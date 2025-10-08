using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Helpdesk.Server.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Helpdesk.Tests.Security;

public class AntiforgeryHandlerFetchTests
{
    private sealed class StubAntiforgery : IAntiforgery
    {
        public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext)
            => new("REQ_TOKEN", "COOKIE_TOKEN", "__RequestVerificationToken", "RequestVerificationToken");
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => GetAndStoreTokens(httpContext);
        public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(true);
        public Task ValidateRequestAsync(HttpContext httpContext) => Task.CompletedTask;
        public string? NewCookieToken() => "COOKIE_TOKEN";
        public string? NewToken() => "REQ_TOKEN";
        public void SetCookieTokenAndHeader(HttpContext httpContext) { }
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext, AntiforgeryTokenSet? oldTokenSet) => GetAndStoreTokens(httpContext);
    }

    private sealed class StubTokenEndpointHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == "/antiforgery/token")
            {
                var resp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"token\":\"REQ_TOKEN\"}", System.Text.Encoding.UTF8, "application/json")
                };
                resp.Headers.TryAddWithoutValidation("Set-Cookie", "X-CSRF=COOKIE_TOKEN; path=/; HttpOnly");
                return Task.FromResult(resp);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class FakeFactory : IHttpClientFactory
    {
        private readonly HttpClient _client = new(new StubTokenEndpointHandler())
        {
            // base not required since tests use absolute URIs
        };
        public HttpClient CreateClient(string name) => _client;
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
    public async Task Handler_Fetches_Token_When_HttpContext_Is_Null()
    {
        var antiforgery = new StubAntiforgery();
        var accessor = new HttpContextAccessor { HttpContext = null };
        var options = Options.Create(new AntiforgeryOptions
        {
            HeaderName = "RequestVerificationToken",
            Cookie = { Name = "X-CSRF" }
        });
        var factory = new FakeFactory();

        var capture = new CaptureHandler();
        var handler = new AntiforgeryHandler(antiforgery, accessor, options, factory)
        {
            InnerHandler = capture
        };

        var client = new HttpClient(handler);
        var resp = await client.PostAsync("http://localhost/auth/login", new StringContent("{}"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        capture.LastRequest!.Headers.TryGetValues("RequestVerificationToken", out var hdr).Should().BeTrue();
        hdr!.Should().ContainSingle().Which.Should().Be("REQ_TOKEN");

        capture.LastRequest.Headers.TryGetValues("Cookie", out var cookieHdr).Should().BeTrue();
        cookieHdr!.Should().ContainSingle().Which.Should().Contain("X-CSRF=COOKIE_TOKEN");
    }
}

