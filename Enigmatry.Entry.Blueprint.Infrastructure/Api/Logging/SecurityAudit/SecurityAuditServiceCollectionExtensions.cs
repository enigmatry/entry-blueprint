using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public static class SecurityAuditServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Azure Monitor sink of the security logger, unless <c>SecurityAudit:Enabled</c> is false; then
    /// security events go to the <c>SecuritySerilog</c> sinks only.
    /// </summary>
    /// <exception cref="InvalidOperationException">The sink is enabled, but its settings are missing or invalid.</exception>
    public static IServiceCollection AppAddSecurityAudit(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(SecurityAuditOptions.SectionName).Get<SecurityAuditOptions>() ?? new SecurityAuditOptions();
        if (!options.Enabled)
        {
            return services;
        }
        if (!options.IsComplete)
        {
            throw new InvalidOperationException(
                "Security events cannot be stored: set SecurityAudit:IngestionEndpoint (an https URL) and SecurityAudit:DcrImmutableId, "
                + "or set SecurityAudit:Enabled to false to run without the Azure Monitor audit log.");
        }

        services.AddSingleton(options);
        services.AddHttpContextAccessor();
        services.AddSingleton<SecurityAuditEnricher>();
        services.AddSingleton<AuditEventMapper>();
        services.AddSingleton<SecurityAuditSink>();
        services.AddSingleton<SecurityAuditLoggerSettings>();
        services.AddSingleton<IAuditEventUploader, LogsIngestionAuditEventUploader>();
        services.AddHealthChecks().AddCheck<SecurityAuditHealthCheck>("security-audit");
        return services;
    }
}
