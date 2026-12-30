using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Serilog.Core;
using Serilog.Events;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditEnricher(IHttpContextAccessor httpContextAccessor) : ILogEventEnricher
{
    // Mapping this in the sink instead would lose the HTTP context and give a retried event a new EventId.
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var httpContext = httpContextAccessor.HttpContext;

        Add(nameof(AuditEvent.EventId), Guid.NewGuid());
        Add(nameof(AuditEvent.ActorId), SecurityAuditActor.GetId(httpContext?.User));
        Add(nameof(AuditEvent.ActorType), GetActorType(httpContext));
        Add(nameof(AuditEvent.SourceIp), httpContext?.Connection.RemoteIpAddress?.ToString());
        Add(nameof(AuditEvent.UserAgent), httpContext?.Request.Headers.UserAgent.ToString());
        Add(nameof(AuditEvent.CorrelationId), Activity.Current?.TraceId.ToHexString() ?? httpContext?.TraceIdentifier);

        void Add(string name, object? value) => logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(name, value));
    }

    private static string GetActorType(HttpContext? httpContext) =>
        httpContext == null ? AuditActorTypes.Service
        : SecurityAuditActor.IsAuthenticated(httpContext.User) ? AuditActorTypes.User
        : AuditActorTypes.Anonymous;
}
