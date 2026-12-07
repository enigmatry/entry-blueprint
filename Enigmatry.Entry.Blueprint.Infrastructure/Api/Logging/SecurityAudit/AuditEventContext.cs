using System.Diagnostics;
using System.Security.Claims;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Microsoft.AspNetCore.Http;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Fills the columns that describe where an event came from (actor, client, correlation, instance) and that the
/// caller left empty. Reads the claims directly instead of using <c>ICurrentUserProvider</c>, which itself writes
/// security events.
/// </summary>
public sealed class AuditEventContext(IHttpContextAccessor httpContextAccessor)
{
    private const string ObjectIdClaimType = "http://schemas.microsoft.com/identity/claims/objectidentifier";

    private static readonly string AppInstance =
        Environment.GetEnvironmentVariable("WEBSITE_INSTANCE_ID") ?? Environment.MachineName;

    public AuditEvent Enrich(AuditEvent auditEvent)
    {
        var httpContext = httpContextAccessor.HttpContext;
        var user = httpContext?.User;
        var isAuthenticated = user?.Identity?.IsAuthenticated == true;

        return auditEvent with
        {
            ActorId = auditEvent.ActorId ?? (isAuthenticated ? GetActorId(user!) : null),
            ActorType = auditEvent.ActorType ?? GetActorType(httpContext, isAuthenticated),
            SourceIp = auditEvent.SourceIp ?? httpContext?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = auditEvent.UserAgent ?? httpContext?.Request.Headers.UserAgent.ToString(),
            CorrelationId = auditEvent.CorrelationId ?? Activity.Current?.TraceId.ToHexString() ?? httpContext?.TraceIdentifier,
            AppInstance = auditEvent.AppInstance ?? AppInstance
        };
    }

    private static string? GetActorId(ClaimsPrincipal user) =>
        user.FindFirstValue(ObjectIdClaimType) ?? user.FindFirstValue("oid") ?? user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.Identity?.Name;

    private static string GetActorType(HttpContext? httpContext, bool isAuthenticated) =>
        httpContext == null ? AuditActorTypes.Service
        : isAuthenticated ? AuditActorTypes.User
        : AuditActorTypes.Anonymous;
}
