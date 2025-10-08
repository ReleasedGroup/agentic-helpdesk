using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Helpdesk.Server.Security;

public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task Invoke(HttpContext context)
    {
        var headers = context.Response.Headers;

        if (!headers.ContainsKey("X-Content-Type-Options"))
            headers["X-Content-Type-Options"] = "nosniff";

        if (!headers.ContainsKey("X-Frame-Options"))
            headers["X-Frame-Options"] = "DENY";

        if (!headers.ContainsKey("Referrer-Policy"))
            headers["Referrer-Policy"] = "no-referrer";

        if (!headers.ContainsKey("Permissions-Policy"))
            headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";

        if (!headers.ContainsKey("Content-Security-Policy"))
        {
            // Conservative CSP compatible with Blazor Server and Tailwind-generated styles.
            // Allows self resources, images/fonts/data URIs, and WebSocket connections for Blazor.
            headers["Content-Security-Policy"] = string.Join(';', new[]
            {
                "default-src 'self'",
                "img-src 'self' data:",
                // Allow inline styles for Blazor framework/runtime updates (no inline scripts allowed)
                "style-src 'self' 'unsafe-inline'",
                "font-src 'self' data:",
                "script-src 'self'", // no inline eval
                // Allow both ws and wss for local dev and production
                "connect-src 'self' ws: wss:",
                "frame-ancestors 'none'"
            });
        }

        return _next(context);
    }
}

public static class SecurityHeadersExtensions
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        return app.UseMiddleware<SecurityHeadersMiddleware>();
    }
}
