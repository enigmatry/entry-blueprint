using JetBrains.Annotations;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

[PublicAPI]
public sealed class SecurityAuditOptions
{
    public const string SectionName = "SecurityAudit";

    // Must match streamName in infra/security-audit/main.bicep.
    public const string StreamName = "Custom-SecurityAudit";
    public const int BatchSize = 500;
    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>Logs ingestion endpoint of the data collection rule (the <c>ingestionEndpoint</c> Bicep output).</summary>
    public string? IngestionEndpoint { get; set; }

    public string? DcrImmutableId { get; set; }
    public int QueueCapacity { get; set; } = 10_000;
    public TimeSpan EnqueueTimeout { get; set; } = TimeSpan.FromMilliseconds(100);
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    public int DegradedQueueDepth => QueueCapacity * 4 / 5;

    // Unreplaced Web Deploy tokens are not absolute URIs, so a deployment without the parameters falls back to the file.
    public bool IsIngestionEnabled =>
        Uri.TryCreate(IngestionEndpoint, UriKind.Absolute, out _) && !String.IsNullOrWhiteSpace(DcrImmutableId);
}
