using System.Diagnostics.Metrics;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Operational telemetry of the audit pipeline. It goes through the normal OpenTelemetry pipeline, never into the
/// audit table, so the alerts on it still work when ingestion is down.
/// </summary>
public sealed class SecurityAuditMetrics
{
    public const string MeterName = "Enigmatry.Entry.Blueprint.SecurityAudit";

    private readonly Meter _meter;
    private readonly Counter<long> _sent;
    private readonly Counter<long> _failed;
    private readonly Counter<long> _dropped;
    private volatile bool _lastUploadFailed;

    public SecurityAuditMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName);
        _sent = _meter.CreateCounter<long>("audit.sent", "{event}", "Audit events stored in the audit table.");
        _failed = _meter.CreateCounter<long>("audit.failed", "{event}", "Audit events in a failed upload attempt.");
        _dropped = _meter.CreateCounter<long>("audit.dropped", "{event}", "Audit events dropped because the buffer was full or Azure Monitor rejected them.");
    }

    public bool LastUploadFailed => _lastUploadFailed;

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

    public void ObserveQueueDepth(Func<int> queueDepth) =>
        _meter.CreateObservableGauge("audit.queue_depth", queueDepth, "{event}", "Audit events waiting for upload.");
}
