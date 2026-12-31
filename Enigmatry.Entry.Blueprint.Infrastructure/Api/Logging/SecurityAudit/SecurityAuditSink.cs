using System.Text.Json;
using Azure;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditSink(
    AuditEventMapper mapper,
    IAuditEventUploader uploader,
    ILogger<SecurityAuditSink> logger) : IBatchedLogEventSink, ILoggingFailureListener, IDisposable
{
    private volatile bool _lastUploadFailed;
    private int _eventsAwaitingRetry;

    public bool LastUploadFailed => _lastUploadFailed;

    public async Task EmitBatchAsync(IReadOnlyCollection<LogEvent> batch)
    {
        try
        {
            await uploader.UploadAsync(batch.Select(mapper.Map).ToList(), CancellationToken.None);
            _lastUploadFailed = false;
            _eventsAwaitingRetry = 0;
        }
        catch (Exception exception) when (IsRejection(exception))
        {
            // Rethrowing would make Serilog retry a batch that can never succeed, blocking the batches behind it.
            OnBatchDropped(batch.Count, exception);
        }
    }

    public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
    {
        _lastUploadFailed = true;
        switch (kind)
        {
            case LoggingFailureKind.Temporary:
                _eventsAwaitingRetry = events?.Count ?? 0;
                logger.LogWarning(exception, "Uploading {BatchSize} security audit events failed and will be retried.", events?.Count);
                break;
            case LoggingFailureKind.Permanent:
                OnBatchDropped(events?.Count ?? 0, exception);
                break;
            case LoggingFailureKind.Final:
            default:
                logger.LogError(exception, "Security audit upload stopped; events still in the queue are lost.");
                break;
        }
    }

    // Serilog disposes the sink after its last upload, but does not report a batch that was still waiting for a retry.
    public void Dispose()
    {
        if (_eventsAwaitingRetry > 0)
        {
            OnBatchDropped(_eventsAwaitingRetry, null);
        }
    }

    private void OnBatchDropped(int count, Exception? exception)
    {
        _lastUploadFailed = true;
        _eventsAwaitingRetry = 0;
        logger.LogError(exception, "Dropped {BatchSize} security audit events that could not be uploaded.", count);
    }

    // 401 and 403 are not rejections: Azure takes minutes to apply a new role assignment.
    private static bool IsRejection(Exception exception) =>
        exception switch
        {
            AggregateException { InnerExceptions.Count: > 0 } aggregate => aggregate.InnerExceptions.All(IsRejection),
            RequestFailedException { Status: >= 400 and < 500 and not (401 or 403 or 408 or 429) } => true,
            JsonException or NotSupportedException => true,
            _ => false
        };
}
