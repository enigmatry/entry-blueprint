using Enigmatry.Entry.Blueprint.ApplicationServices.Auditing;
using Enigmatry.Entry.Blueprint.Domain.Products.DomainEvents;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Enigmatry.Entry.Blueprint.Infrastructure.Authorization;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class AuditEventMapperFixture
{
    private static readonly string AssemblyVersion = typeof(ProductCreatedDomainEvent).Assembly.GetName().Version!.ToString();
    private readonly AuditEventMapper _mapper = new();

    [Test]
    public async Task WarningIsMappedToAFailureOfTheWritingClassWithoutTheStackTrace()
    {
        var exception = CreateThrownException("Token expired.");

        var logEvent = CaptureLogEvent<SecurityLoggingAuthorizationMiddlewareResultHandler>(logger =>
            logger.Warning(exception, "User {UserId} was denied access to {Path}.", 42, "/api/users"));
        var auditEvent = _mapper.Map(logEvent);

        await Verify(auditEvent);
    }

    [Test]
    public async Task DomainEventIsMappedToASuccessfulDataChangeNamedAfterTheEvent()
    {
        var logEvent = CaptureLogEvent<AuditableDomainEventNotificationHandler<ProductCreatedDomainEvent>>(logger =>
            logger.Information("Event name: {EventName}, Payload: {@Payload}, initiated by user: {UserId}",
                "ProductCreated", new { Name = "Book" }, 42));
        var auditEvent = _mapper.Map(logEvent);

        await Verify(auditEvent).ScrubLinesWithReplace(line => line.Replace(AssemblyVersion, "{Version}", StringComparison.Ordinal));
    }

    private static LogEvent CaptureLogEvent<TSource>(Action<ILogger> write)
    {
        var sink = new CapturingSink();
        using var logger = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(sink).CreateLogger();
        write(logger.ForContext<TSource>());
        return sink.LogEvent.ShouldNotBeNull();
    }

    private static InvalidOperationException CreateThrownException(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }

    private sealed class CapturingSink : ILogEventSink
    {
        public LogEvent? LogEvent { get; private set; }

        public void Emit(LogEvent logEvent) => LogEvent = logEvent;
    }
}
