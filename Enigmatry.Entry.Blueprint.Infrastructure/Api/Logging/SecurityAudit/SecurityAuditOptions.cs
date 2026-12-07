using JetBrains.Annotations;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

[PublicAPI]
public sealed class SecurityAuditOptions
{
    public const string SectionName = "SecurityAudit";

    /// <summary>Logs ingestion endpoint of the data collection rule (the <c>ingestionEndpoint</c> Bicep output).</summary>
    public string? IngestionEndpoint { get; set; }

    public string? DcrImmutableId { get; set; }
    public string StreamName { get; set; } = "Custom-SecurityAudit";
    public int QueueCapacity { get; set; } = 10_000;
    public int BatchSize { get; set; } = 500;
    public TimeSpan EnqueueTimeout { get; set; } = TimeSpan.FromMilliseconds(100);
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromSeconds(1);
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(1);
    public int DegradedQueueDepth { get; set; } = 8_000;

    // Unreplaced Web Deploy tokens are not absolute URIs, so a deployment without the parameters falls back to the file.
    public bool IsIngestionEnabled =>
        Uri.TryCreate(IngestionEndpoint, UriKind.Absolute, out _) && !String.IsNullOrWhiteSpace(DcrImmutableId);
}
