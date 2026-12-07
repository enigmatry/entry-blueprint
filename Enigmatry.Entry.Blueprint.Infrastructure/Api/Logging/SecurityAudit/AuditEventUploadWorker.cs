using System.Text.Json;
using Azure;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Uploads buffered audit events in batches. Transient failures are retried with exponential backoff; a batch that
/// Azure Monitor rejects is dropped and counted, so it cannot block the batches behind it. On shutdown the buffer is
/// completed and drained until the host's shutdown timeout runs out.
/// </summary>
public sealed class AuditEventUploadWorker(
    AuditEventBuffer buffer,
    IAuditEventUploader uploader,
    SecurityAuditOptions options,
    SecurityAuditMetrics metrics,
    TimeProvider timeProvider,
    ILogger<AuditEventUploadWorker> logger) : BackgroundService
{
    private readonly CancellationTokenSource _uploadAbort = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Deliberately not stoppingToken: the loop ends when StopAsync completes the buffer and it is empty.
            while (await buffer.Reader.WaitToReadAsync(_uploadAbort.Token))
            {
                await UploadAsync(ReadBatch(), _uploadAbort.Token);
            }
        }
        catch (OperationCanceledException) when (_uploadAbort.IsCancellationRequested)
        {
            logger.LogWarning("Shutdown timed out with {QueuedEvents} security audit events not uploaded.", buffer.Count);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        buffer.Complete();
        await using var abortOnTimeout = cancellationToken.Register(_uploadAbort.Cancel);
        await base.StopAsync(cancellationToken);
    }

    public override void Dispose()
    {
        _uploadAbort.Dispose();
        base.Dispose();
    }

    private List<AuditEvent> ReadBatch()
    {
        var batch = new List<AuditEvent>(SecurityAuditOptions.BatchSize);
        while (batch.Count < SecurityAuditOptions.BatchSize && buffer.Reader.TryRead(out var auditEvent))
        {
            batch.Add(auditEvent);
        }
        return batch;
    }

    private async Task UploadAsync(List<AuditEvent> batch, CancellationToken cancellationToken)
    {
        var delay = options.InitialRetryDelay;
        while (true)
        {
            try
            {
                await uploader.UploadAsync(batch, cancellationToken);
                metrics.RecordSent(batch.Count);
                return;
            }
            catch (Exception exception) when (IsPermanent(exception))
            {
                metrics.RecordFailed(batch.Count);
                metrics.RecordDropped(batch.Count);
                logger.LogError(exception, "Azure Monitor rejected {BatchSize} security audit events; they are dropped.", batch.Count);
                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                metrics.RecordFailed(batch.Count);
                logger.LogWarning(exception, "Uploading {BatchSize} security audit events failed, retrying in {RetryDelay}.", batch.Count, delay);
                await Task.Delay(delay, timeProvider, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, SecurityAuditOptions.MaxRetryDelay.Ticks));
            }
        }
    }

    // A rejected payload fails the same way on every retry. 401/403 are retried: a new role assignment takes minutes
    // to propagate, and a missing one shows up in audit.failed and the health check either way.
    private static bool IsPermanent(Exception exception) =>
        exception switch
        {
            AggregateException { InnerExceptions.Count: > 0 } aggregate => aggregate.InnerExceptions.All(IsPermanent),
            RequestFailedException { Status: >= 400 and < 500 and not (401 or 403 or 408 or 429) } => true,
            JsonException or NotSupportedException => true,
            _ => false
        };
}
