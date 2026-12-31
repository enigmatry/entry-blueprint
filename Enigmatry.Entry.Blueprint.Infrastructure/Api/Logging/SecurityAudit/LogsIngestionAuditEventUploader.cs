using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Identity;
using Azure.Monitor.Ingestion;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Uploads through the Azure Monitor Logs Ingestion API. The app identity only holds Monitoring Metrics Publisher on
/// the data collection rule, so it can append rows but not read, change or delete them.
/// </summary>
public sealed class LogsIngestionAuditEventUploader(
    SecurityAuditOptions options,
    TokenCredential? credential = null,
    HttpPipelineTransport? transport = null) : IAuditEventUploader
{
    private readonly LogsIngestionClient _client =
        new(new Uri(options.IngestionEndpoint!), credential ?? new DefaultAzureCredential(), CreateClientOptions(transport));

    // Throws when any part of the upload fails, because no UploadFailed handler is set.
    public Task UploadAsync(IReadOnlyCollection<AuditEvent> auditEvents, CancellationToken cancellationToken) =>
        _client.UploadAsync(options.DcrImmutableId, SecurityAuditOptions.StreamName, auditEvents, cancellationToken: cancellationToken);

    private static LogsIngestionClientOptions CreateClientOptions(HttpPipelineTransport? transport)
    {
        var clientOptions = new LogsIngestionClientOptions();
        if (transport != null)
        {
            clientOptions.Transport = transport;
        }
        // Serilog waits for a running upload on shutdown and retries failed batches itself.
        clientOptions.Retry.NetworkTimeout = TimeSpan.FromSeconds(10);
        clientOptions.Retry.MaxRetries = 0;
        clientOptions.AddPolicy(new TimeoutAsFailurePolicy(), HttpPipelinePosition.PerCall);
        return clientOptions;
    }
}
