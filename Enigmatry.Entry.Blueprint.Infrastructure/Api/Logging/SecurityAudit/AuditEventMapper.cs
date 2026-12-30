using System.Globalization;
using Enigmatry.Entry.Blueprint.ApplicationServices.Auditing;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Security;
using Enigmatry.Entry.Blueprint.Infrastructure.Authorization;
using Enigmatry.Entry.Blueprint.Infrastructure.Identity;
using Serilog.Events;
using Serilog.Parsing;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Maps a message-template event written through <see cref="ISecurityLogger{TCategoryName}"/> onto the audit schema.
/// The event type follows from the writing class, the outcome from the level (warning and above is a failure), and
/// the rendered message and template properties go into <see cref="AuditEvent.Details"/>.
/// </summary>
public sealed class AuditEventMapper
{
    private const string SourceContextProperty = "SourceContext";
    private const string EventNameProperty = "EventName";

    private static readonly string AppInstance =
        Environment.GetEnvironmentVariable("WEBSITE_INSTANCE_ID") ?? Environment.MachineName;

    private static readonly (string SourceContextFragment, string EventType)[] EventTypesBySource =
    [
        (nameof(SecurityLoggingJwtBearerEvents), AuditEventTypes.Authentication),
        (nameof(CurrentUserProvider), AuditEventTypes.Authentication),
        (nameof(SystemUserProvider), AuditEventTypes.Authentication),
        (nameof(SecurityLoggingAuthorizationMiddlewareResultHandler), AuditEventTypes.Authorization),
        (nameof(AuditableDomainEventNotificationHandler<>), AuditEventTypes.DataChange)
    ];

    public AuditEvent Map(LogEvent logEvent)
    {
        var sourceContext = GetScalar(logEvent, SourceContextProperty);

        var details = new Dictionary<string, object?>
        {
            ["Message"] = logEvent.RenderMessage(CultureInfo.InvariantCulture),
            ["Level"] = logEvent.Level.ToString(),
            [SourceContextProperty] = sourceContext
        };
        // Template properties only: enricher and log-context properties are file output or duplicate a column.
        foreach (var token in logEvent.MessageTemplate.Tokens)
        {
            if (token is PropertyToken { PropertyName: var name } && logEvent.Properties.TryGetValue(name, out var value))
            {
                details[name] = ToPlainValue(value);
            }
        }
        if (logEvent.Exception is { } exception)
        {
            // Type and message only: stack traces and inner exceptions can carry tokens or connection details.
            details["ExceptionType"] = exception.GetType().FullName;
            details["ExceptionMessage"] = exception.Message;
        }

        return new AuditEvent
        {
            EventId = Guid.TryParse(GetScalar(logEvent, nameof(AuditEvent.EventId)), out var eventId) ? eventId : Guid.NewGuid(),
            TimeGenerated = logEvent.Timestamp.ToUniversalTime(),
            EventType = GetEventType(sourceContext),
            Action = GetScalar(logEvent, EventNameProperty) ?? GetShortName(sourceContext),
            Outcome = logEvent.Level >= LogEventLevel.Warning ? AuditOutcomes.Failure : AuditOutcomes.Success,
            ActorId = GetScalar(logEvent, nameof(AuditEvent.ActorId)),
            ActorType = GetScalar(logEvent, nameof(AuditEvent.ActorType)),
            SourceIp = GetScalar(logEvent, nameof(AuditEvent.SourceIp)),
            UserAgent = GetScalar(logEvent, nameof(AuditEvent.UserAgent)),
            CorrelationId = GetScalar(logEvent, nameof(AuditEvent.CorrelationId)),
            AppInstance = AppInstance,
            Details = details
        };
    }

    private static string GetEventType(string? sourceContext)
    {
        if (sourceContext != null)
        {
            foreach (var (fragment, eventType) in EventTypesBySource)
            {
                if (sourceContext.Contains(fragment, StringComparison.Ordinal))
                {
                    return eventType;
                }
            }
        }
        return AuditEventTypes.Security;
    }

    private static string GetShortName(string? sourceContext)
    {
        if (String.IsNullOrEmpty(sourceContext))
        {
            return AuditEventTypes.Security;
        }
        var name = sourceContext.AsSpan();
        var genericMarker = name.IndexOf('`');
        if (genericMarker >= 0)
        {
            name = name[..genericMarker];
        }
        return name[(name.LastIndexOf('.') + 1)..].ToString();
    }

    private static string? GetScalar(LogEvent logEvent, string propertyName) =>
        logEvent.Properties.TryGetValue(propertyName, out var value) && value is ScalarValue { Value: { } scalar }
            ? Convert.ToString(scalar, CultureInfo.InvariantCulture)
            : null;

    private static object? ToPlainValue(LogEventPropertyValue value) =>
        value switch
        {
            ScalarValue { Value: null } => null,
            ScalarValue { Value: string or bool or int or long or double or decimal or Guid } scalar => scalar.Value,
            ScalarValue scalar => Convert.ToString(scalar.Value, CultureInfo.InvariantCulture),
            _ => value.ToString()
        };
}
