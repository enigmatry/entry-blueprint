using Enigmatry.Entry.Blueprint.Core.Logging;
using Serilog;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Fallback when ingestion is not configured: writes through the security logger, whose <c>AuditTo</c> sinks
/// throw when a write fails, so the event still fails closed. The local file is not a tamper-resistant audit record.
/// </summary>
public sealed class FileAuditEventWriter(SecuritySerilogLogger securityLogger, AuditEventContext context) : IAuditEventWriter
{
    private readonly ILogger _logger = securityLogger.Logger.ForContext<FileAuditEventWriter>();

    public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        var enriched = context.Enrich(auditEvent);
        _logger.Information("Audit event {EventId}: {EventType} {Action} {Outcome} by {ActorType} {ActorId} on {TargetType} {TargetId}. Details: {@Details}",
            enriched.EventId, enriched.EventType, enriched.Action, enriched.Outcome, enriched.ActorType, enriched.ActorId,
            enriched.TargetType, enriched.TargetId, enriched.Details);
        return Task.CompletedTask;
    }
}
