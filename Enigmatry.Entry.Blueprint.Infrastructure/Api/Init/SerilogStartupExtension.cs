using System.Reflection;
using Enigmatry.Entry.AspNetCore.OpenTelemetry;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Settings.Configuration;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Init;

public static class SerilogStartupExtension
{
    private const string SecurityLogConfigurationSection = "SecuritySerilog";

    public static LoggerConfiguration AppConfigureSerilog(this LoggerConfiguration loggerConfiguration, IConfiguration configuration)
    {
        var loggerSectionExists = configuration.GetSection("Serilog").Exists();
        if (!loggerSectionExists)
        {
            // we might not have logger section in the tests only
            return loggerConfiguration;
        }
        loggerConfiguration
            .ReadFrom.Configuration(configuration)
            .ApplyCommonEnrichers();

        // for enabling self diagnostics see https://github.com/serilog/serilog/wiki/Debugging-and-Diagnostics
        // Serilog.Debugging.SelfLog.Enable(Console.Error);

        return loggerConfiguration;
    }

    /// <summary>
    /// Configures the dedicated security/audit logger. Sinks and level overrides come from the
    /// <c>SecuritySerilog</c> configuration section (an <c>AuditTo</c> file, so write failures throw), plus the
    /// Logs Ingestion queue sink when it is configured; without either, security events are not persisted.
    /// </summary>
    public static LoggerConfiguration AppConfigureSecuritySerilog(this LoggerConfiguration loggerConfiguration, IConfiguration configuration,
        ILogEventSink? auditEventSink = null)
    {
        loggerConfiguration
            .ApplyCommonEnrichers()
            .ReadFrom.Configuration(configuration, new ConfigurationReaderOptions { SectionName = SecurityLogConfigurationSection });
        if (auditEventSink != null)
        {
            // WriteTo, not AuditTo: the queue never throws, it counts what it drops.
            loggerConfiguration.WriteTo.Sink(auditEventSink);
        }
        return loggerConfiguration;
    }

    private static LoggerConfiguration ApplyCommonEnrichers(this LoggerConfiguration loggerConfiguration) =>
        loggerConfiguration
            .Enrich.FromLogContext()
            .Enrich.WithThreadId()
            .Enrich.WithProcessId()
            .Enrich.WithMachineName()
            .Enrich.With(new OperationIdEnricher())
            .Enrich.WithProperty("AppVersion", Assembly.GetEntryAssembly()!.GetName().Version!);
}
