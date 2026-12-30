using System.Net;
using System.Security.Claims;
using Azure;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using FakeItEasy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class SecurityAuditSinkFixture
{
    private List<AuditEvent> _uploaded = null!;
    private IAuditEventUploader _uploader = null!;
    private SecurityAuditMetrics _metrics = null!;
    private SecurityAuditSink _sink = null!;

    [SetUp]
    public void SetUp()
    {
        _uploaded = [];
        _uploader = A.Fake<IAuditEventUploader>();
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Invokes((IReadOnlyCollection<AuditEvent> events, CancellationToken _) => _uploaded.AddRange(events));
        _metrics = SecurityAuditTestData.CreateMetrics();
        _sink = new SecurityAuditSink(new AuditEventMapper(), _uploader, _metrics, NullLogger<SecurityAuditSink>.Instance);
    }

    [Test]
    public void LoggedEventIsUploadedOnDisposeWithTheUserOfTheRequest()
    {
        var httpContextAccessor = new HttpContextAccessor();
        var settings = new SecurityAuditLoggerSettings(new SecurityAuditOptions(), new SecurityAuditEnricher(httpContextAccessor, _metrics), _sink);
        using (var serilogLogger = new SecuritySerilogLogger(new ConfigurationBuilder().Build(), settings))
        {
            httpContextAccessor.HttpContext = CreateHttpContext("user-1", "10.0.0.1");
            new SecurityLogger<SecurityAuditSinkFixture>(serilogLogger).LogSecurityWarning("Access denied.");
            httpContextAccessor.HttpContext = null;
        }

        var auditEvent = _uploaded.ShouldHaveSingleItem();
        (auditEvent.ActorId, auditEvent.ActorType, auditEvent.SourceIp).ShouldBe(("user-1", AuditActorTypes.User, "10.0.0.1"));
    }

    [TestCase(503)]
    [TestCase(429)]
    [TestCase(403)]
    public async Task TransientFailureIsRethrownSoThatSerilogRetriesTheBatch(int status)
    {
        ArrangeUploadFailure(status);

        await Should.ThrowAsync<RequestFailedException>(() => _sink.EmitBatchAsync([CreateLogEvent()]));
    }

    [Test]
    public async Task RejectedBatchIsCountedAsDroppedInsteadOfRetried()
    {
        var dropped = new List<long>();
        using var listener = SecurityAuditTestData.ListenTo("audit.dropped", dropped);
        ArrangeUploadFailure(400);

        await _sink.EmitBatchAsync([CreateLogEvent(), CreateLogEvent()]);

        dropped.ShouldBe([2]);
        _metrics.LastUploadFailed.ShouldBeTrue();
    }

    [Test]
    public void BatchThatSerilogGivesUpOnIsCountedAsDropped()
    {
        var dropped = new List<long>();
        using var listener = SecurityAuditTestData.ListenTo("audit.dropped", dropped);

        _sink.OnLoggingFailed(this, LoggingFailureKind.Permanent, "dropping the current batch", [CreateLogEvent()], null);

        dropped.ShouldBe([1]);
    }

    [Test]
    public async Task RetriedEventKeepsItsEventId()
    {
        var logEvent = CreateLogEvent();
        new SecurityAuditEnricher(new HttpContextAccessor(), _metrics).Enrich(logEvent, new PropertyFactory());

        await _sink.EmitBatchAsync([logEvent]);
        await _sink.EmitBatchAsync([logEvent]);

        _uploaded.Select(e => e.EventId).Distinct().ShouldHaveSingleItem();
    }

    private void ArrangeUploadFailure(int status) =>
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Throws(new RequestFailedException(status, "Upload failed."));

    private static LogEvent CreateLogEvent() =>
        new(DateTimeOffset.UnixEpoch, LogEventLevel.Warning, null, new MessageTemplateParser().Parse("Access denied."), []);

    private static DefaultHttpContext CreateHttpContext(string userId, string ipAddress) =>
        new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")),
            Connection = { RemoteIpAddress = IPAddress.Parse(ipAddress) }
        };

    private sealed class PropertyFactory : ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) => new(name, new ScalarValue(value));
    }
}
