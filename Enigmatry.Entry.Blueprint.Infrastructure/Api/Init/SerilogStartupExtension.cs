using System.Reflection;
using Enigmatry.Entry.AspNetCore.OpenTelemetry;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Configuration;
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
    /// <c>SecuritySerilog</c> configuration section (a local file in Development only), plus the
    /// Azure Monitor sink when ingestion is configured; without either, security events are not persisted.
    /// </summary>
    public static LoggerConfiguration AppConfigureSecuritySerilog(this LoggerConfiguration loggerConfiguration, IConfiguration configuration,
        ILoggerSettings? auditSettings = null)
    {
        loggerConfiguration
            .ApplyCommonEnrichers()
            .ReadFrom.Configuration(configuration, new ConfigurationReaderOptions { SectionName = SecurityLogConfigurationSection });
        if (auditSettings != null)
        {
            loggerConfiguration.ReadFrom.Settings(auditSettings);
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
