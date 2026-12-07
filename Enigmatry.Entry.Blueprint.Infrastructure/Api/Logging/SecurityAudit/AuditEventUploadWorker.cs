using Enigmatry.Entry.Blueprint.Core.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Uploads queued audit events in batches, retrying with exponential backoff (fail open), and emits a heartbeat
/// event per instance so the workspace-side silence alert can tell a stopped app from a quiet one. On shutdown the
/// queue is completed and drained until the host's shutdown timeout runs out.
/// </summary>
public sealed class AuditEventUploadWorker(
    AuditEventBuffer buffer,
    IAuditEventUploader uploader,
    AuditEventContext context,
    SecurityAuditOptions options,
    SecurityAuditMetrics metrics,
    SecurityAuditUploadStatus uploadStatus,
    TimeProvider timeProvider,
    ILogger<AuditEventUploadWorker> logger) : BackgroundService
{
    private readonly CancellationTokenSource _heartbeatStop = new();
    private readonly CancellationTokenSource _uploadAbort = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var heartbeats = SendHeartbeatsAsync(_heartbeatStop.Token);
        try
        {
            // Deliberately not stoppingToken: the loop ends when StopAsync completes the queue and it is empty.
            while (await buffer.Reader.WaitToReadAsync(_uploadAbort.Token))
            {
                await UploadWithRetryAsync(ReadBatch(), _uploadAbort.Token);
            }
        }
        catch (OperationCanceledException) when (_uploadAbort.IsCancellationRequested)
        {
            logger.LogWarning("Shutdown timed out with {QueuedEvents} security audit events not uploaded.", buffer.Count);
        }
        await heartbeats;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await _heartbeatStop.CancelAsync();
        buffer.Complete();
        await using var abortOnTimeout = cancellationToken.Register(_uploadAbort.Cancel);
        await base.StopAsync(cancellationToken);
    }

    public override void Dispose()
    {
        _heartbeatStop.Dispose();
        _uploadAbort.Dispose();
        base.Dispose();
    }

    private List<AuditEvent> ReadBatch()
    {
        var batch = new List<AuditEvent>(options.BatchSize);
        while (batch.Count < options.BatchSize && buffer.Reader.TryRead(out var auditEvent))
        {
            batch.Add(auditEvent);
        }
        return batch;
    }

    private async Task UploadWithRetryAsync(List<AuditEvent> batch, CancellationToken cancellationToken)
    {
        var delay = options.InitialRetryDelay;
        while (true)
        {
            try
            {
                await uploader.UploadAsync(batch, cancellationToken);
                metrics.RecordSent(batch.Count);
                uploadStatus.ReportSuccess();
                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                metrics.RecordFailed(batch.Count);
                uploadStatus.ReportFailure();
                logger.LogWarning(exception, "Uploading {BatchSize} security audit events failed, retrying in {RetryDelay}.", batch.Count, delay);
                await Task.Delay(delay, timeProvider, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, options.MaxRetryDelay.Ticks));
            }
        }
    }

    private async Task SendHeartbeatsAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(options.HeartbeatInterval, timeProvider);
        try
        {
            // Checked first: ExecuteAsync runs on the thread pool, so StopAsync may already have completed the buffer.
            while (!cancellationToken.IsCancellationRequested)
            {
                buffer.Enqueue(context.Enrich(new AuditEvent
                {
                    TimeGenerated = timeProvider.GetUtcNow(),
                    EventType = AuditEventTypes.Heartbeat,
                    Action = AuditEventTypes.Heartbeat,
                    Outcome = AuditOutcomes.Success,
                    ActorType = AuditActorTypes.Service
                }));
                await timer.WaitForNextTickAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by StopAsync.
        }
    }
}
