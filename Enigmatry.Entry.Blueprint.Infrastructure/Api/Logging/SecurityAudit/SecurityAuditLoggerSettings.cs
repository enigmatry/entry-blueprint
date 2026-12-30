using Serilog;
using Serilog.Configuration;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public sealed class SecurityAuditLoggerSettings(SecurityAuditOptions options, SecurityAuditEnricher enricher, SecurityAuditSink sink) : ILoggerSettings
{
    public void Configure(LoggerConfiguration loggerConfiguration) =>
        loggerConfiguration
            .Enrich.With(enricher)
            .WriteTo.Fallible(writeTo => writeTo.Sink(sink, new BatchingOptions
            {
                BatchSizeLimit = SecurityAuditOptions.BatchSize,
                QueueLimit = options.QueueCapacity,
                RetryTimeLimit = options.RetryTimeLimit
            }), sink);
}
