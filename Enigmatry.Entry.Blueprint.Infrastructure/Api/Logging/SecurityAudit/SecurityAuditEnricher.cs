using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Identity.Web;
using Serilog.Core;
using Serilog.Events;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditEnricher(IHttpContextAccessor httpContextAccessor, SecurityAuditMetrics metrics) : ILogEventEnricher
{
    // Mapping this in the sink instead would lose the HTTP context and give a retried event a new EventId.
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        metrics.RecordReceived();

        var httpContext = httpContextAccessor.HttpContext;
        var user = httpContext?.User;
        var isAuthenticated = user?.Identity?.IsAuthenticated == true;

        Add(nameof(AuditEvent.EventId), Guid.NewGuid());
        Add(nameof(AuditEvent.ActorId), isAuthenticated ? GetActorId(user!) : null);
        Add(nameof(AuditEvent.ActorType), GetActorType(httpContext, isAuthenticated));
        Add(nameof(AuditEvent.SourceIp), httpContext?.Connection.RemoteIpAddress?.ToString());
        Add(nameof(AuditEvent.UserAgent), httpContext?.Request.Headers.UserAgent.ToString());
        Add(nameof(AuditEvent.CorrelationId), Activity.Current?.TraceId.ToHexString() ?? httpContext?.TraceIdentifier);

        void Add(string name, object? value) => logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(name, value));
    }

    // ICurrentUserProvider would recurse here: it writes security events itself.
    private static string? GetActorId(ClaimsPrincipal user) =>
        user.GetObjectId() ?? user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.Identity?.Name;

    private static string GetActorType(HttpContext? httpContext, bool isAuthenticated) =>
        httpContext == null ? AuditActorTypes.Service
        : isAuthenticated ? AuditActorTypes.User
        : AuditActorTypes.Anonymous;
}
