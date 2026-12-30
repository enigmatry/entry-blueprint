using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public static class SecurityAuditServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Azure Monitor sink of the security logger when the <c>SecurityAudit</c> section holds an
    /// ingestion endpoint and DCR; without, security events go to the <c>SecuritySerilog</c> sinks only.
    /// </summary>
    public static IServiceCollection AppAddSecurityAudit(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(SecurityAuditOptions.SectionName).Get<SecurityAuditOptions>() ?? new SecurityAuditOptions();
        if (!options.IsIngestionEnabled)
        {
            return services;
        }

        services.AddSingleton(options);
        services.AddMetrics();
        services.AddHttpContextAccessor();
        services.AddSingleton<SecurityAuditMetrics>();
        services.AddSingleton<SecurityAuditEnricher>();
        services.AddSingleton<AuditEventMapper>();
        services.AddSingleton<SecurityAuditSink>();
        services.AddSingleton<SecurityAuditLoggerSettings>();
        services.AddSingleton<IAuditEventUploader, LogsIngestionAuditEventUploader>();
        services.AddHealthChecks().AddCheck<SecurityAuditHealthCheck>("security-audit");
        return services;
    }
}
