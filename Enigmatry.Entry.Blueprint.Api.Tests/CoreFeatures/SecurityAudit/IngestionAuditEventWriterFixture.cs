using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using FakeItEasy;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class IngestionAuditEventWriterFixture
{
    [Test]
    public async Task FailedUploadFailsTheWrite()
    {
        var uploader = A.Fake<IAuditEventUploader>();
        A.CallTo(() => uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Throws(new InvalidOperationException("Ingestion unavailable."));
        var writer = new IngestionAuditEventWriter(uploader, new AuditEventContext(new HttpContextAccessor()),
            SecurityAuditTestData.CreateMetrics());

        await Should.ThrowAsync<InvalidOperationException>(() =>
            writer.WriteAsync(SecurityAuditTestData.CreateAuditEvent(), CancellationToken.None));
    }
}
