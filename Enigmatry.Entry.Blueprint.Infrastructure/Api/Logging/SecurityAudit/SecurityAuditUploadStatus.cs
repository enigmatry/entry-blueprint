namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditUploadStatus
{
    private volatile bool _lastUploadFailed;

    public bool LastUploadFailed => _lastUploadFailed;

    public void ReportSuccess() => _lastUploadFailed = false;

    public void ReportFailure() => _lastUploadFailed = true;
}
