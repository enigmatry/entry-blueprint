using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class AuditEventBufferFixture
{
    [Test]
    public void EventIsDroppedAndCountedWhenTheBufferStaysFull()
    {
        var dropped = new List<long>();
        using var listener = SecurityAuditTestData.ListenTo("audit.dropped", dropped);
        var options = new SecurityAuditOptions { QueueCapacity = 1, EnqueueTimeout = TimeSpan.FromMilliseconds(10) };
        var buffer = new AuditEventBuffer(options, SecurityAuditTestData.CreateMetrics());

        buffer.Enqueue(SecurityAuditTestData.CreateAuditEvent());
        buffer.Enqueue(SecurityAuditTestData.CreateAuditEvent());

        buffer.Count.ShouldBe(1);
        dropped.ShouldBe([1]);
    }
}
