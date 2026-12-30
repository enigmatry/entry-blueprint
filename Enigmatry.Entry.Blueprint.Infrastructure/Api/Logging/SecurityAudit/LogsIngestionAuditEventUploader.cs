using Azure.Identity;
using Azure.Monitor.Ingestion;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Uploads through the Azure Monitor Logs Ingestion API. The app identity only holds Monitoring Metrics Publisher on
/// the data collection rule, so it can append rows but not read, change or delete them.
/// </summary>
public sealed class LogsIngestionAuditEventUploader(SecurityAuditOptions options) : IAuditEventUploader
{
    private readonly LogsIngestionClient _client = new(new Uri(options.IngestionEndpoint!), new DefaultAzureCredential(), CreateClientOptions());

    // Throws when any part of the upload fails, because no UploadFailed handler is set.
    public Task UploadAsync(IReadOnlyCollection<AuditEvent> auditEvents, CancellationToken cancellationToken) =>
        _client.UploadAsync(options.DcrImmutableId, SecurityAuditOptions.StreamName, auditEvents, cancellationToken: cancellationToken);

    private static LogsIngestionClientOptions CreateClientOptions()
    {
        var clientOptions = new LogsIngestionClientOptions();
        // Serilog waits for a running upload on shutdown and retries failed batches itself.
        clientOptions.Retry.NetworkTimeout = TimeSpan.FromSeconds(10);
        clientOptions.Retry.MaxRetries = 0;
        return clientOptions;
    }
}
