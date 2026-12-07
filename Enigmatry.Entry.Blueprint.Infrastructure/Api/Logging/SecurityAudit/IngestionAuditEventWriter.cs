using Enigmatry.Entry.Blueprint.Core.Logging;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class IngestionAuditEventWriter(
    IAuditEventUploader uploader,
    AuditEventContext context,
    SecurityAuditMetrics metrics) : IAuditEventWriter
{
    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        try
        {
            await uploader.UploadAsync([context.Enrich(auditEvent)], cancellationToken);
        }
        catch
        {
            metrics.RecordFailed(1);
            throw;
        }
        metrics.RecordSent(1);
    }
}
