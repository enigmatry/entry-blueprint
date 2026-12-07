namespace Enigmatry.Entry.Blueprint.Core.Logging;

/// <summary>
/// Writes privileged audit events fail closed: the returned task completes only once the event is stored and
/// throws when it is not, so the caller's action fails with it. Use <see cref="ISecurityLogger{TCategoryName}"/>
/// for everything else.
/// </summary>
public interface IAuditEventWriter
{
    public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken);
}
