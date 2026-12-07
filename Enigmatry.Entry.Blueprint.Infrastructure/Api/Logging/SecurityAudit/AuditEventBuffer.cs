using System.Threading.Channels;
using Enigmatry.Entry.Blueprint.Core.Logging;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Bounded queue between the request threads and <see cref="AuditEventUploadWorker"/>. When it is full a writer
/// waits <see cref="SecurityAuditOptions.EnqueueTimeout"/> and then drops the event, counting it in <c>audit.dropped</c>.
/// </summary>
public sealed class AuditEventBuffer
{
    private readonly Channel<AuditEvent> _channel;
    private readonly TimeSpan _enqueueTimeout;
    private readonly SecurityAuditMetrics _metrics;

    public AuditEventBuffer(SecurityAuditOptions options, SecurityAuditMetrics metrics)
    {
        _enqueueTimeout = options.EnqueueTimeout;
        _metrics = metrics;
        _channel = Channel.CreateBounded<AuditEvent>(new BoundedChannelOptions(options.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });
        metrics.ObserveQueueDepth(() => Count);
    }

    public int Count => _channel.Reader.Count;

    public ChannelReader<AuditEvent> Reader => _channel.Reader;

    public void Enqueue(AuditEvent auditEvent)
    {
        if (_channel.Writer.TryWrite(auditEvent) || TryWriteWithinTimeout(auditEvent))
        {
            return;
        }
        _metrics.RecordDropped();
    }

    public void Complete() => _channel.Writer.TryComplete();

    private bool TryWriteWithinTimeout(AuditEvent auditEvent)
    {
        using var timeout = new CancellationTokenSource(_enqueueTimeout);
        try
        {
            // Serilog sinks are synchronous; the wait is bounded by EnqueueTimeout.
            _channel.Writer.WriteAsync(auditEvent, timeout.Token).AsTask().GetAwaiter().GetResult();
            return true;
        }
        catch (Exception exception) when (exception is OperationCanceledException or ChannelClosedException)
        {
            return false;
        }
    }
}
