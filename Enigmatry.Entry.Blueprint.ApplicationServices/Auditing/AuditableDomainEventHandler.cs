using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Domain.Auditing;
using Enigmatry.Entry.Blueprint.Domain.Identity;
using Enigmatry.Entry.Core;
using JetBrains.Annotations;
using MediatR;

namespace Enigmatry.Entry.Blueprint.ApplicationServices.Auditing;

/// <summary>
/// Domain events are published inside the command's transaction before it commits, so when the fail-closed write
/// of a privileged event throws, the command fails and its changes roll back.
/// </summary>
[UsedImplicitly]
public class AuditableDomainEventNotificationHandler<T>(
    ISecurityLogger<AuditableDomainEventNotificationHandler<T>> logger,
    IAuditEventWriter auditEventWriter,
    ICurrentUserProvider currentUserProvider,
    ITimeProvider timeProvider)
    : INotificationHandler<T>
    where T : AuditableDomainEvent
{
    public async Task Handle(T notification, CancellationToken cancellationToken)
    {
        if (!notification.IsPrivileged)
        {
            logger.LogSecurityInformation("Event name: {EventName}, Payload: {@Payload}, initiated by user: {UserId}",
                notification.EventName, notification.AuditPayload, currentUserProvider.UserId);
            return;
        }

        await auditEventWriter.WriteAsync(new AuditEvent
        {
            TimeGenerated = timeProvider.UtcNow,
            EventType = AuditEventTypes.AccountChange,
            Action = notification.EventName,
            Outcome = AuditOutcomes.Success,
            ActorId = currentUserProvider.UserId?.ToString(),
            Details = new Dictionary<string, object?> { ["Payload"] = notification.AuditPayload }
        }, cancellationToken);
    }
}
