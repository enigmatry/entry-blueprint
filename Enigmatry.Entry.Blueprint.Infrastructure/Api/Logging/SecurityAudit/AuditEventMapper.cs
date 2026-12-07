using System.Globalization;
using Enigmatry.Entry.Blueprint.ApplicationServices.Auditing;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Security;
using Enigmatry.Entry.Blueprint.Infrastructure.Authorization;
using Enigmatry.Entry.Blueprint.Infrastructure.Identity;
using Serilog.Events;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

/// <summary>
/// Maps a message-template event written through <see cref="ISecurityLogger{TCategoryName}"/> onto the audit schema.
/// The event type follows from the writing class, the outcome from the level (warning and above is a failure), and
/// the rendered message and template properties go into <see cref="AuditEvent.Details"/>.
/// </summary>
public sealed class AuditEventMapper(AuditEventContext context)
{
    private const string SourceContextProperty = "SourceContext";
    private const string EventNameProperty = "EventName";

    private static readonly (string SourceContextFragment, string EventType)[] EventTypesBySource =
    [
        (nameof(SecurityLoggingJwtBearerEvents), AuditEventTypes.Authentication),
        (nameof(CurrentUserProvider), AuditEventTypes.Authentication),
        (nameof(SystemUserProvider), AuditEventTypes.Authentication),
        (nameof(SecurityLoggingAuthorizationMiddlewareResultHandler), AuditEventTypes.Authorization),
        (nameof(AuditableDomainEventNotificationHandler<>), AuditEventTypes.DataChange)
    ];

    // Enrichers add these for the file output; they carry no audit information or duplicate a column.
    private static readonly HashSet<string> ExcludedProperties =
        [SourceContextProperty, EventNameProperty, "ThreadId", "ProcessId", "MachineName", "AppVersion", "OperationId"];

    public AuditEvent Map(LogEvent logEvent)
    {
        var sourceContext = GetScalar(logEvent, SourceContextProperty);

        var details = new Dictionary<string, object?>
        {
            ["Message"] = logEvent.RenderMessage(CultureInfo.InvariantCulture),
            ["Level"] = logEvent.Level.ToString(),
            [SourceContextProperty] = sourceContext
        };
        foreach (var (name, value) in logEvent.Properties.Where(p => !ExcludedProperties.Contains(p.Key)))
        {
            details[name] = ToPlainValue(value);
        }
        if (logEvent.Exception is { } exception)
        {
            // Type and message only: stack traces and inner exceptions can carry tokens or connection details.
            details["ExceptionType"] = exception.GetType().FullName;
            details["ExceptionMessage"] = exception.Message;
        }

        return context.Enrich(new AuditEvent
        {
            TimeGenerated = logEvent.Timestamp.ToUniversalTime(),
            EventType = GetEventType(sourceContext),
            Action = GetScalar(logEvent, EventNameProperty) ?? GetShortName(sourceContext),
            Outcome = logEvent.Level >= LogEventLevel.Warning ? AuditOutcomes.Failure : AuditOutcomes.Success,
            Details = details
        });
    }

    private static string GetEventType(string? sourceContext) =>
        EventTypesBySource
            .Where(e => sourceContext?.Contains(e.SourceContextFragment, StringComparison.Ordinal) == true)
            .Select(e => e.EventType)
            .FirstOrDefault(AuditEventTypes.Security);

    private static string GetShortName(string? sourceContext)
    {
        if (String.IsNullOrEmpty(sourceContext))
        {
            return AuditEventTypes.Security;
        }
        var withoutGenericArguments = sourceContext.Split('`')[0];
        return withoutGenericArguments.Split('.')[^1];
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
