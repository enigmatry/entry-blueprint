using System.Net;
using System.Security.Claims;
using Azure;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using FakeItEasy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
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
    private SecurityAuditSink _sink = null!;

    [SetUp]
    public void SetUp()
    {
        _uploaded = [];
        _uploader = A.Fake<IAuditEventUploader>();
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Invokes((IReadOnlyCollection<AuditEvent> events, CancellationToken _) => _uploaded.AddRange(events));
        _sink = CreateSink(NullLogger<SecurityAuditSink>.Instance);
    }

    [TearDown]
    public void TearDown() => _sink.Dispose();

    [Test]
    public async Task LoggedEventIsUploadedOnDisposeWithTheUserOfTheRequest()
    {
        var httpContextAccessor = new HttpContextAccessor();
        using (var serilogLogger = CreateSerilogLogger(_sink, httpContextAccessor))
        {
            httpContextAccessor.HttpContext = CreateHttpContext("user-1", "10.0.0.1");
            new SecurityLogger<SecurityAuditSinkFixture>(serilogLogger).LogSecurityWarning("Access denied.");
            httpContextAccessor.HttpContext = null;
        }

        await Verify(_uploaded);
    }

    [TestCase(503)]
    [TestCase(429)]
    [TestCase(403)]
    public async Task TransientFailureIsRethrownSoThatSerilogRetriesTheBatch(int status)
    {
        _ = ArrangeUploadFailure(status);

        await Should.ThrowAsync<RequestFailedException>(() => _sink.EmitBatchAsync([CreateLogEvent()]));
    }

    [Test]
    public async Task RejectedBatchIsReportedAsFailedInsteadOfRetried()
    {
        _ = ArrangeUploadFailure(400);

        await _sink.EmitBatchAsync([CreateLogEvent(), CreateLogEvent()]);

        _sink.LastUploadFailed.ShouldBeTrue();
    }

    [Test]
    public async Task FailureIsClearedByTheNextSuccessfulUpload()
    {
        _sink.OnLoggingFailed(this, LoggingFailureKind.Temporary, "failed emitting a batch", [CreateLogEvent()], null);
        var failedBeforeRetry = _sink.LastUploadFailed;

        await _sink.EmitBatchAsync([CreateLogEvent()]);

        (failedBeforeRetry, _sink.LastUploadFailed).ShouldBe((true, false));
    }

    [Test]
    public async Task RetriedEventKeepsItsEventId()
    {
        var logEvent = CreateLogEvent();
        new SecurityAuditEnricher(new HttpContextAccessor()).Enrich(logEvent, new PropertyFactory());

        await _sink.EmitBatchAsync([logEvent]);
        await _sink.EmitBatchAsync([logEvent]);

        _uploaded.Select(e => e.EventId).Distinct().ShouldHaveSingleItem();
    }

    [Test]
    public async Task BatchWaitingForARetryIsReportedAsLostOnShutdown()
    {
        var uploadStarted = ArrangeUploadFailure(503);
        var applicationLogger = A.Fake<ILogger<SecurityAuditSink>>();
        using var sink = CreateSink(applicationLogger);

        using (var serilogLogger = CreateSerilogLogger(sink, new HttpContextAccessor()))
        {
            new SecurityLogger<SecurityAuditSinkFixture>(serilogLogger).LogSecurityWarning("Access denied.");
            await uploadStarted.WaitAsync(TimeSpan.FromSeconds(30));
        }

        ShouldHaveLoggedOneError(applicationLogger);
    }

    private SecurityAuditSink CreateSink(ILogger<SecurityAuditSink> logger) => new(new AuditEventMapper(), _uploader, logger);

    private Task ArrangeUploadFailure(int status)
    {
        var uploadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        A.CallTo(() => _uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Invokes(() => uploadStarted.TrySetResult())
            .Throws(new RequestFailedException(status, "Upload failed."));
        return uploadStarted.Task;
    }

    private static void ShouldHaveLoggedOneError(ILogger<SecurityAuditSink> logger) =>
        A.CallTo(logger)
            .Where(call => call.Method.Name == "Log" && call.GetArgument<LogLevel>(0) == LogLevel.Error)
            .MustHaveHappenedOnceExactly();

    private static SecuritySerilogLogger CreateSerilogLogger(SecurityAuditSink sink, IHttpContextAccessor httpContextAccessor) =>
        new(new ConfigurationBuilder().Build(), new SecurityAuditLoggerSettings(new SecurityAuditEnricher(httpContextAccessor), sink));

    private static LogEvent CreateLogEvent() =>
        new(DateTimeOffset.UnixEpoch, LogEventLevel.Warning, null, new MessageTemplateParser().Parse("Access denied."), []);

    private static DefaultHttpContext CreateHttpContext(string userId, string ipAddress) =>
        new()
        {
            TraceIdentifier = "trace-1",
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")),
            Connection = { RemoteIpAddress = IPAddress.Parse(ipAddress) }
        };

    private sealed class PropertyFactory : ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) => new(name, new ScalarValue(value));
    }
}
