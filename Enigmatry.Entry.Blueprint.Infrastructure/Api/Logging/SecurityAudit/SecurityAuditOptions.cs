using JetBrains.Annotations;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

[PublicAPI]
public sealed class SecurityAuditOptions
{
    public const string SectionName = "SecurityAudit";

    // Must match the stream name in the data collection rule.
    public const string StreamName = "Custom-SecurityAudit";
    public const int BatchSize = 500;

    public string? IngestionEndpoint { get; set; }
    public string? DcrImmutableId { get; set; }

    public bool IsIngestionEnabled =>
        Uri.TryCreate(IngestionEndpoint, UriKind.Absolute, out _) && !String.IsNullOrWhiteSpace(DcrImmutableId);
}
