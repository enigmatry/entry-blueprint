using Enigmatry.Entry.Blueprint.ApplicationServices.Auditing;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Domain.Products.DomainEvents;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Enigmatry.Entry.Blueprint.Infrastructure.Authorization;
using Microsoft.AspNetCore.Http;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class AuditEventMapperFixture
{
    private readonly AuditEventMapper _mapper = new(new AuditEventContext(new HttpContextAccessor()));

    [Test]
    public void WarningIsMappedToAFailureOfTheWritingClassWithoutTheStackTrace()
    {
        var exception = CreateThrownException("Token expired.");

        var logEvent = CaptureLogEvent<SecurityLoggingAuthorizationMiddlewareResultHandler>(logger =>
            logger.Warning(exception, "User {UserId} was denied access to {Path}.", 42, "/api/users"));
        var auditEvent = _mapper.Map(logEvent);

        auditEvent.EventType.ShouldBe(AuditEventTypes.Authorization);
        auditEvent.Action.ShouldBe(nameof(SecurityLoggingAuthorizationMiddlewareResultHandler));
        auditEvent.Outcome.ShouldBe(AuditOutcomes.Failure);
        auditEvent.ActorType.ShouldBe(AuditActorTypes.Service);
        auditEvent.Details["Message"].ShouldBe("User 42 was denied access to \"/api/users\".");
        auditEvent.Details["UserId"].ShouldBe(42);
        auditEvent.Details["ExceptionType"].ShouldBe(typeof(InvalidOperationException).FullName);
        auditEvent.Details["ExceptionMessage"].ShouldBe("Token expired.");
        auditEvent.Details.Values.OfType<string>().ShouldNotContain(value => value.Contains(nameof(CreateThrownException), StringComparison.Ordinal));
    }

    [Test]
    public void DomainEventIsMappedToASuccessfulDataChangeNamedAfterTheEvent()
    {
        var logEvent = CaptureLogEvent<AuditableDomainEventNotificationHandler<ProductCreatedDomainEvent>>(logger =>
            logger.Information("Event name: {EventName}, initiated by user: {UserId}", "ProductCreated", 42));
        var auditEvent = _mapper.Map(logEvent);

        auditEvent.EventType.ShouldBe(AuditEventTypes.DataChange);
        auditEvent.Action.ShouldBe("ProductCreated");
        auditEvent.Outcome.ShouldBe(AuditOutcomes.Success);
        auditEvent.Details.ShouldNotContainKey("EventName");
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
