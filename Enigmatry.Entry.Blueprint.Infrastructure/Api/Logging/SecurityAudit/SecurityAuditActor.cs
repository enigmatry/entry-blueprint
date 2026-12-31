using System.Security.Claims;
using Microsoft.Identity.Web;
using Serilog.Context;
using Serilog.Core.Enrichers;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public static class SecurityAuditActor
{
    public static IDisposable PushToLogContext(ClaimsPrincipal? user) =>
        IsAuthenticated(user)
            ? LogContext.Push(
                new PropertyEnricher(nameof(AuditEvent.ActorId), GetId(user)),
                new PropertyEnricher(nameof(AuditEvent.ActorType), AuditActorTypes.User))
            : LogContext.Push();

    public static bool IsAuthenticated(ClaimsPrincipal? user) => user?.Identity?.IsAuthenticated == true;

    // ICurrentUserProvider would recurse here: it writes security events itself.
    public static string? GetId(ClaimsPrincipal? user) =>
        IsAuthenticated(user)
            ? user!.GetObjectId() ?? user!.FindFirstValue(ClaimTypes.NameIdentifier) ?? user!.Identity?.Name
            : null;
}
