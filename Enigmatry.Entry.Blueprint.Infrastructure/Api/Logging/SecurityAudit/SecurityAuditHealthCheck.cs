using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditHealthCheck(SecurityAuditMetrics metrics) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(metrics.LastUploadFailed
            ? HealthCheckResult.Degraded("The last security audit upload failed.")
            : HealthCheckResult.Healthy());
}
