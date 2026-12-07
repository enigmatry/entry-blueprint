using JetBrains.Annotations;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// One row of the <c>SecurityAudit_CL</c> table. Property names are the column names.
/// </summary>
[PublicAPI]
public sealed record AuditEvent
{
    public required DateTimeOffset TimeGenerated { get; init; }
    public Guid EventId { get; init; } = Guid.NewGuid();
    public required string EventType { get; init; }
    public required string Action { get; init; }
    public required string Outcome { get; init; }
    public string? ActorId { get; init; }
    public string? ActorType { get; init; }
    public string? TargetType { get; init; }
    public string? TargetId { get; init; }
    public string? SourceIp { get; init; }
    public string? UserAgent { get; init; }
    public string? CorrelationId { get; init; }
    public string? AppInstance { get; init; }
    public IReadOnlyDictionary<string, object?> Details { get; init; } = new Dictionary<string, object?>();
}
