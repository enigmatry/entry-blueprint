using System.Diagnostics.Metrics;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditMetrics
{
    public const string MeterName = "Enigmatry.Entry.Blueprint.SecurityAudit";

    private readonly Meter _meter;
    private readonly Counter<long> _received;
    private readonly Counter<long> _sent;
    private readonly Counter<long> _failed;
    private readonly Counter<long> _dropped;
    private volatile bool _lastUploadFailed;

    public SecurityAuditMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName);
        _received = _meter.CreateCounter<long>("audit.received", "{event}", "Audit events logged; the ones missing from audit.sent are queued or lost.");
        _sent = _meter.CreateCounter<long>("audit.sent", "{event}", "Audit events stored in the audit table.");
        _failed = _meter.CreateCounter<long>("audit.failed", "{event}", "Audit events in a failed upload attempt.");
        _dropped = _meter.CreateCounter<long>("audit.dropped", "{event}", "Audit events dropped after Azure Monitor rejected them or retrying took too long.");
    }

    public bool LastUploadFailed => _lastUploadFailed;

    public void RecordReceived() => _received.Add(1);

    public void RecordSent(int count)
    {
        _sent.Add(count);
        _lastUploadFailed = false;
    }

    public void RecordFailed(int count)
    {
        _failed.Add(count);
        _lastUploadFailed = true;
    }

    public void RecordDropped(int count) => _dropped.Add(count);
}
