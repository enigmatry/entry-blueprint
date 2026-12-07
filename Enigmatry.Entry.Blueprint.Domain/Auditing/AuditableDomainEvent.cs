using Enigmatry.Entry.Core.Entities;

namespace Enigmatry.Entry.Blueprint.Domain.Auditing;

public abstract record AuditableDomainEvent(string EventName) : DomainEvent
{
    public abstract object AuditPayload { get; }

    /// <summary>
    /// Privileged events (account, role and permission changes) are audited fail closed: when the audit event
    /// cannot be stored, the command that raised it fails and its transaction rolls back.
    /// </summary>
    public virtual bool IsPrivileged => false;
}
