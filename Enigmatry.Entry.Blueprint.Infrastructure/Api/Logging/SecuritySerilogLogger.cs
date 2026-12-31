using Enigmatry.Entry.Blueprint.Infrastructure.Api.Init;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging;

/// <summary>
/// Standalone Serilog logger for security and audit events. It is deliberately independent of the
/// Microsoft.Extensions.Logging / OpenTelemetry pipeline so that <c>ClearProviders()</c> in the Aspire
/// ServiceDefaults cannot remove it and so that security events never get mixed into the application log.
/// The <paramref name="auditSettings"/> are registered unless <c>SecurityAudit:Enabled</c> is false.
/// </summary>
public sealed class SecuritySerilogLogger(IConfiguration configuration, SecurityAuditLoggerSettings? auditSettings = null) : IDisposable
{
    public ILogger Logger { get; } =
        new LoggerConfiguration().AppConfigureSecuritySerilog(configuration, auditSettings).CreateLogger();

    public void Dispose() => (Logger as IDisposable)?.Dispose();
}
