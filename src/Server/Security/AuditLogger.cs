using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

namespace Helpdesk.Server.Security;

public interface IAuditLogger
{
    void Log(string action, object? details = null);
}

internal sealed class AuditLogger : IAuditLogger
{
    private readonly ILogger<AuditLogger> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AuditLogger(ILogger<AuditLogger> logger, IHttpContextAccessor httpContextAccessor)
    {
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    public void Log(string action, object? details = null)
    {
        var http = _httpContextAccessor.HttpContext;
        var user = http?.User;
        string? actorId = null, actorName = null, actorEmail = null;
        if (user?.Identity?.IsAuthenticated == true)
        {
            actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            actorName = user.Identity?.Name;
            actorEmail = user.FindFirstValue(ClaimTypes.Email);
        }

        var ip = http?.Connection?.RemoteIpAddress?.ToString();
        var traceId = http?.TraceIdentifier;

        _logger.LogInformation(
            "AUDIT {Action} ActorId={ActorId} ActorName={ActorName} ActorEmail={ActorEmail} Ip={Ip} TraceId={TraceId} {@Details}",
            action,
            actorId,
            actorName,
            actorEmail,
            ip,
            traceId,
            details);
    }
}
