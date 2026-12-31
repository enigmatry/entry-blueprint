using System.Net;
using Azure.Core;
using Azure.Core.Pipeline;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class LogsIngestionAuditEventUploaderFixture
{
    private const int MoreThanHalfOfTheRequestLimit = 600 * 1024;

    [Test]
    public async Task TimeoutOfOneRequestOfASplitUploadFailsTheUpload()
    {
        using var handler = new FirstRequestTimesOutHandler();
        using var transport = new HttpClientTransport(handler);
        var uploader = new LogsIngestionAuditEventUploader(
            new SecurityAuditOptions { IngestionEndpoint = "https://dcr.example.com", DcrImmutableId = "dcr-1" },
            DelegatedTokenCredential.Create((_, _) => new AccessToken("token", DateTimeOffset.MaxValue)),
            transport);

        await Should.ThrowAsync<AggregateException>(() => uploader.UploadAsync([CreateLargeEvent(), CreateLargeEvent()], CancellationToken.None));

        handler.RequestCount.ShouldBe(2);
    }

    private static AuditEvent CreateLargeEvent() =>
        new()
        {
            TimeGenerated = DateTimeOffset.UnixEpoch,
            EventType = AuditEventTypes.Security,
            Action = "Test",
            Outcome = AuditOutcomes.Success,
            UserAgent = new string('a', MoreThanHalfOfTheRequestLimit)
        };

    private sealed class FirstRequestTimesOutHandler : HttpMessageHandler
    {
        private int _requestCount;

        public int RequestCount => _requestCount;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Interlocked.Increment(ref _requestCount) == 1
                ? throw new TaskCanceledException("The operation was cancelled because it exceeded the configured timeout.")
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }
}
