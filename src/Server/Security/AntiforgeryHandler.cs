using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Antiforgery;
// Note: keep dependencies minimal to avoid DI issues in SSR navigation
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Helpdesk.Server.Security;

public class AntiforgeryHandler : DelegatingHandler
{
    private readonly IAntiforgery _antiforgery;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IHttpClientFactory? _httpClientFactory;
    private readonly AntiforgeryOptions _options;

    public AntiforgeryHandler(IAntiforgery antiforgery, IHttpContextAccessor httpContextAccessor, IOptions<AntiforgeryOptions> options, IHttpClientFactory? httpClientFactory = null)
    {
        _antiforgery = antiforgery;
        _httpContextAccessor = httpContextAccessor;
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Only attach antiforgery token for unsafe HTTP methods
        var method = request.Method.Method;
        if (HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method))
        {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext is not null)
            {
                AttachTokensFromHttpContext(request, httpContext);
            }
            else
            {
                // In Blazor Server circuits there is no HttpContext. Fall back to fetching a token from the helper endpoint.
                TryAttachTokensByFetchingAsync(request, cancellationToken).GetAwaiter().GetResult();
            }
        }

        return base.SendAsync(request, cancellationToken);
    }

    private void AttachTokensFromHttpContext(HttpRequestMessage request, HttpContext httpContext)
    {
        var tokens = _antiforgery.GetAndStoreTokens(httpContext);
        if (string.IsNullOrEmpty(tokens.RequestToken)) return;

        var headerName = string.IsNullOrWhiteSpace(_options.HeaderName) ? "RequestVerificationToken" : _options.HeaderName;
        request.Headers.Remove(headerName);
        request.Headers.Add(headerName, tokens.RequestToken);

        if (!string.IsNullOrWhiteSpace(tokens.CookieToken))
        {
            var cookieName = _options.Cookie?.Name ?? ".AspNetCore.Antiforgery";
            var cookiePair = $"{cookieName}={tokens.CookieToken}";
            if (request.Headers.Contains("Cookie"))
            {
                var existing = string.Join("; ", request.Headers.GetValues("Cookie"));
                if (!existing.Contains(cookiePair, StringComparison.Ordinal))
                {
                    request.Headers.Remove("Cookie");
                    request.Headers.Add("Cookie", string.IsNullOrEmpty(existing) ? cookiePair : $"{existing}; {cookiePair}");
                }
            }
            else
            {
                request.Headers.Add("Cookie", cookiePair);
            }
        }
    }

    private async Task TryAttachTokensByFetchingAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            if (_httpClientFactory is null || request.RequestUri is null || !request.RequestUri.IsAbsoluteUri)
                return;

            // Build token endpoint on same origin (respecting any path base is out of scope; token endpoint is rooted).
            var baseUri = new Uri(request.RequestUri.GetLeftPart(UriPartial.Authority));
            var tokenUri = new Uri(baseUri, "/antiforgery/token");

            var client = _httpClientFactory.CreateClient("antiforgery-fetch");
            using var resp = await client.GetAsync(tokenUri, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return;

            string? headerToken = null;
            try
            {
                using var s = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                var doc = await JsonDocument.ParseAsync(s, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (doc.RootElement.TryGetProperty("token", out var tokenProp) && tokenProp.ValueKind == JsonValueKind.String)
                {
                    headerToken = tokenProp.GetString();
                }
            }
            catch { /* ignore parse errors */ }
            if (string.IsNullOrEmpty(headerToken)) return;

            var headerName = string.IsNullOrWhiteSpace(_options.HeaderName) ? "RequestVerificationToken" : _options.HeaderName;
            request.Headers.Remove(headerName);
            request.Headers.Add(headerName, headerToken);

            // Attempt to capture antiforgery cookie from Set-Cookie
            var cookieName = _options.Cookie?.Name ?? ".AspNetCore.Antiforgery";
            if (resp.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var sc in setCookies)
                {
                    // naive parse: find the cookie with the configured name
                    var idx = sc.IndexOf(cookieName + "=", StringComparison.Ordinal);
                    if (idx >= 0)
                    {
                        var end = sc.IndexOf(';', idx);
                        var pair = end >= 0 ? sc.Substring(idx, end - idx) : sc.Substring(idx);
                        if (!string.IsNullOrWhiteSpace(pair))
                        {
                            if (request.Headers.Contains("Cookie"))
                            {
                                var existing = string.Join("; ", request.Headers.GetValues("Cookie"));
                                request.Headers.Remove("Cookie");
                                request.Headers.Add("Cookie", string.IsNullOrEmpty(existing) ? pair : $"{existing}; {pair}");
                            }
                            else
                            {
                                request.Headers.Add("Cookie", pair);
                            }
                        }
                        break;
                    }
                }
            }
        }
        catch
        {
            // Best-effort: if fetch fails, proceed without tokens — API endpoints may be exempt.
        }
    }
}
