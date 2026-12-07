using System.Collections.Concurrent;
using Azure;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class AuditEventUploadWorkerFixture
{
    private readonly SecurityAuditOptions _options = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private ConcurrentQueue<AuditEvent> _uploaded = null!;
    private IAuditEventUploader _uploader = null!;
    private AuditEventBuffer _buffer = null!;
    private SecurityAuditMetrics _metrics = null!;

    [SetUp]
    public void SetUp()
    {
        _uploaded = new ConcurrentQueue<AuditEvent>();
        _uploader = A.Fake<IAuditEventUploader>();
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Invokes((IReadOnlyCollection<AuditEvent> events, CancellationToken _) =>
            {
                foreach (var auditEvent in events)
                {
                    _uploaded.Enqueue(auditEvent);
                }
            });
        _metrics = SecurityAuditTestData.CreateMetrics();
        _buffer = new AuditEventBuffer(_options, _metrics);
    }

    [Test]
    public async Task QueuedEventsAreUploadedAndTheBufferIsDrainedOnStop()
    {
        var queued = Enumerable.Range(0, 3).Select(_ => SecurityAuditTestData.CreateAuditEvent()).ToList();
        queued.ForEach(_buffer.Enqueue);

        await RunWorkerAsync();

        queued.Select(e => e.EventId).ShouldBeSubsetOf(_uploaded.Select(e => e.EventId));
        _buffer.Count.ShouldBe(0);
    }

    [Test]
    public async Task TransientUploadFailureIsRetried()
    {
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Throws(new RequestFailedException(503, "Service unavailable.")).Once();
        var queued = SecurityAuditTestData.CreateAuditEvent();
        _buffer.Enqueue(queued);

        await RunWorkerAsync();

        _uploaded.Select(e => e.EventId).ShouldContain(queued.EventId);
        _metrics.LastUploadFailed.ShouldBeFalse();
    }

    [Test]
    public async Task RejectedBatchIsDroppedWithoutBlockingTheNextBatch()
    {
        var dropped = new List<long>();
        using var listener = SecurityAuditTestData.ListenTo("audit.dropped", dropped);
        var rejectedBatchSeen = new TaskCompletionSource();
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Invokes(() => rejectedBatchSeen.TrySetResult())
            .Throws(new RequestFailedException(400, "Invalid payload.")).Once();
        var rejected = SecurityAuditTestData.CreateAuditEvent();
        var next = SecurityAuditTestData.CreateAuditEvent();
        _buffer.Enqueue(rejected);

        await RunWorkerAsync(async () =>
        {
            await rejectedBatchSeen.Task.WaitAsync(TimeSpan.FromSeconds(10));
            _buffer.Enqueue(next);
        });

        _uploaded.Select(e => e.EventId).ShouldBe([next.EventId]);
        dropped.ShouldBe([1]);
    }

    private async Task RunWorkerAsync(Func<Task>? whileRunning = null)
    {
        using var worker = new AuditEventUploadWorker(_buffer, _uploader, _options, _metrics, TimeProvider.System,
            NullLogger<AuditEventUploadWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        if (whileRunning != null)
        {
            await whileRunning();
        }
        await worker.StopAsync(CancellationToken.None);
    }
}
