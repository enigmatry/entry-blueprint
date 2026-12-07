using System.Collections.Concurrent;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using FakeItEasy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class AuditEventUploadWorkerFixture
{
    private readonly SecurityAuditOptions _options = new()
    {
        HeartbeatInterval = TimeSpan.FromHours(1),
        InitialRetryDelay = TimeSpan.FromMilliseconds(1)
    };

    private ConcurrentQueue<AuditEvent> _uploaded = null!;
    private IAuditEventUploader _uploader = null!;
    private AuditEventBuffer _buffer = null!;
    private SecurityAuditUploadStatus _uploadStatus = null!;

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
        _buffer = new AuditEventBuffer(_options, SecurityAuditTestData.CreateMetrics());
        _uploadStatus = new SecurityAuditUploadStatus();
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
    public async Task HeartbeatIsUploadedOnStart() =>
        await RunWorkerAsync(async () =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!_uploaded.Any(e => e.EventType == AuditEventTypes.Heartbeat))
            {
                await Task.Delay(10, timeout.Token);
            }
        });

    [Test]
    public async Task FailedUploadIsRetried()
    {
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Throws(new InvalidOperationException("Ingestion unavailable.")).Once();
        var queued = SecurityAuditTestData.CreateAuditEvent();
        _buffer.Enqueue(queued);

        await RunWorkerAsync();

        _uploaded.Select(e => e.EventId).ShouldContain(queued.EventId);
        _uploadStatus.LastUploadFailed.ShouldBeFalse();
    }

    private async Task RunWorkerAsync(Func<Task>? whileRunning = null)
    {
        using var worker = new AuditEventUploadWorker(_buffer, _uploader, new AuditEventContext(new HttpContextAccessor()),
            _options, SecurityAuditTestData.CreateMetrics(), _uploadStatus, TimeProvider.System,
            NullLogger<AuditEventUploadWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        if (whileRunning != null)
        {
            await whileRunning();
        }
        await worker.StopAsync(CancellationToken.None);
    }
}
