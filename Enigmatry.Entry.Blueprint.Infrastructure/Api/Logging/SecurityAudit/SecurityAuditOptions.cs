using JetBrains.Annotations;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

[PublicAPI]
public sealed class SecurityAuditOptions
{
    public const string SectionName = "SecurityAudit";

    // Must match the stream name in the data collection rule.
    public const string StreamName = "Custom-SecurityAudit";
    public const int BatchSize = 500;
    public static readonly TimeSpan RetryTimeLimit = TimeSpan.FromHours(1);

    public bool Enabled { get; set; } = true;
    public string? IngestionEndpoint { get; set; }
    public string? DcrImmutableId { get; set; }

    public bool IsComplete =>
        Uri.TryCreate(IngestionEndpoint, UriKind.Absolute, out var endpoint)
        && endpoint.Scheme == Uri.UriSchemeHttps
        && !String.IsNullOrWhiteSpace(DcrImmutableId);
}
