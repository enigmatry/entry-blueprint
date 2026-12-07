using System.Diagnostics.Metrics;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Microsoft.Extensions.DependencyInjection;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

internal static class SecurityAuditTestData
{
    public static SecurityAuditMetrics CreateMetrics() =>
        new(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

    public static AuditEvent CreateAuditEvent() =>
        new()
        {
            TimeGenerated = DateTimeOffset.UtcNow,
            EventType = AuditEventTypes.Authentication,
            Action = "Login",
            Outcome = AuditOutcomes.Failure
        };

    /// <summary>Collects the measurements of one audit instrument, from every meter factory.</summary>
    public static MeterListener ListenTo(string instrumentName, List<long> measurements)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == SecurityAuditMetrics.MeterName && instrument.Name == instrumentName)
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>((_, measurement, _, _) => measurements.Add(measurement));
        listener.Start();
        return listener;
    }
}
