using Serilog.Core;
using Serilog.Events;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Serilog sink of the security logger that hands events to the upload buffer. Deliberately not registered as
/// <see cref="ILogEventSink"/>: <c>ReadFrom.Services</c> would then attach it to the application logger.
/// </summary>
public sealed class AuditEventBufferSink(AuditEventMapper mapper, AuditEventBuffer buffer) : ILogEventSink
{
    public void Emit(LogEvent logEvent) => buffer.Enqueue(mapper.Map(logEvent));
}
