using Enigmatry.Entry.Blueprint.Core.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public static class SecurityAuditServiceCollectionExtensions
{
    /// <summary>
    /// Registers the security audit pipeline. With an ingestion endpoint and DCR configured in the
    /// <c>SecurityAudit</c> section, events go to the Logs Ingestion API; without, privileged events are written to
    /// the <c>SecuritySerilog</c> audit file only.
    /// </summary>
    public static IServiceCollection AppAddSecurityAudit(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(SecurityAuditOptions.SectionName).Get<SecurityAuditOptions>() ?? new SecurityAuditOptions();
        services.AddSingleton(options);
        services.AddMetrics();
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SecurityAuditMetrics>();
        services.AddSingleton<AuditEventContext>();

        if (!options.IsIngestionEnabled)
        {
            services.AddSingleton<IAuditEventWriter, FileAuditEventWriter>();
            return services;
        }

        services.AddSingleton<AuditEventMapper>();
        services.AddSingleton<AuditEventBuffer>();
        services.AddSingleton<AuditEventBufferSink>();
        services.AddSingleton<SecurityAuditUploadStatus>();
        services.AddSingleton<IAuditEventUploader, LogsIngestionAuditEventUploader>();
        services.AddSingleton<IAuditEventWriter, IngestionAuditEventWriter>();
        services.AddHostedService<AuditEventUploadWorker>();
        services.AddHealthChecks().AddCheck<SecurityAuditHealthCheck>("security-audit");
        return services;
    }
}
