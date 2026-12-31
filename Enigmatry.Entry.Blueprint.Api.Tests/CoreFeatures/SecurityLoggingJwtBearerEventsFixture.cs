using System.Security.Claims;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Enigmatry.Entry.Blueprint.Infrastructure.Api.Security;
using FakeItEasy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures;

[Category("unit")]
public class SecurityLoggingJwtBearerEventsFixture
{
    [Test]
    public async Task ValidatedTokenIsAuditedWithItsUserBeforeTheRequestUserIsSet()
    {
        var uploaded = new List<AuditEvent>();
        var uploader = A.Fake<IAuditEventUploader>();
        A.CallTo(() => uploader.UploadAsync(A<IReadOnlyCollection<AuditEvent>>._, A<CancellationToken>._))
            .Invokes((IReadOnlyCollection<AuditEvent> events, CancellationToken _) => uploaded.AddRange(events));
        var httpContextAccessor = new HttpContextAccessor();
        using var sink = new SecurityAuditSink(new AuditEventMapper(), uploader, NullLogger<SecurityAuditSink>.Instance);

        using (var serilogLogger = CreateSerilogLogger(httpContextAccessor, sink))
        {
            httpContextAccessor.HttpContext = CreateHttpContext(serilogLogger);
            await new SecurityLoggingJwtBearerEvents().TokenValidated(CreateContext(httpContextAccessor.HttpContext, "user-1"));
        }

        await Verify(uploaded);
    }

    private static SecuritySerilogLogger CreateSerilogLogger(IHttpContextAccessor httpContextAccessor, SecurityAuditSink sink)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["SecuritySerilog:MinimumLevel:Default"] = "Debug" })
            .Build();
        return new SecuritySerilogLogger(configuration, new SecurityAuditLoggerSettings(new SecurityAuditEnricher(httpContextAccessor), sink));
    }

    private static DefaultHttpContext CreateHttpContext(SecuritySerilogLogger serilogLogger) =>
        new()
        {
            TraceIdentifier = "trace-1",
            RequestServices = new ServiceCollection()
                .AddSingleton<ISecurityLogger<SecurityLoggingJwtBearerEvents>>(new SecurityLogger<SecurityLoggingJwtBearerEvents>(serilogLogger))
                .BuildServiceProvider()
        };

    private static TokenValidatedContext CreateContext(HttpContext httpContext, string userId) =>
        new(httpContext, new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)), new JwtBearerOptions())
        {
            Principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Bearer"))
        };
}
