using Azure.Identity;
using Azure.Monitor.Ingestion;
using Enigmatry.Entry.Blueprint.Core.Logging;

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
        // Privileged events upload inside the command's transaction: a slow endpoint must not hold its locks for
        // the SDK default of 100 seconds.
        clientOptions.Retry.NetworkTimeout = TimeSpan.FromSeconds(10);
        return clientOptions;
    }
}
