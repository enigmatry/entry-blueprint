using JetBrains.Annotations;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

[PublicAPI]
public sealed class SecurityAuditOptions
{
    public const string SectionName = "SecurityAudit";

    // Must match streamName in infra/security-audit/main.bicep.
    public const string StreamName = "Custom-SecurityAudit";
    public const int BatchSize = 500;

    public string? IngestionEndpoint { get; set; }
    public string? DcrImmutableId { get; set; }
    public int QueueCapacity { get; set; } = 10_000;
    public TimeSpan RetryTimeLimit { get; set; } = TimeSpan.FromHours(1);

    // Web Deploy leaves the __token__ in place when a parameter is missing; that is not an absolute URI.
    public bool IsIngestionEnabled =>
        Uri.TryCreate(IngestionEndpoint, UriKind.Absolute, out _) && !String.IsNullOrWhiteSpace(DcrImmutableId);
}
