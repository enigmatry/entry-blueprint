using Enigmatry.Entry.Blueprint.Core.Logging;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public interface IAuditEventUploader
{
    public Task UploadAsync(IReadOnlyCollection<AuditEvent> auditEvents, CancellationToken cancellationToken);
}
