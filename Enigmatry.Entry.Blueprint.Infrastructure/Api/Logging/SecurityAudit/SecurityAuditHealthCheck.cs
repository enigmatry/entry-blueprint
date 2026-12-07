using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditHealthCheck(
    AuditEventBuffer buffer,
    SecurityAuditMetrics metrics,
    SecurityAuditOptions options) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var result = metrics.LastUploadFailed
            ? HealthCheckResult.Degraded("The last security audit upload failed.")
            : buffer.Count > options.DegradedQueueDepth
                ? HealthCheckResult.Degraded($"{buffer.Count} security audit events are waiting for upload.")
                : HealthCheckResult.Healthy();
        return Task.FromResult(result);
    }
}
