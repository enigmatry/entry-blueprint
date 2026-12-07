using Enigmatry.Entry.Blueprint.ApplicationServices.Auditing;
using Enigmatry.Entry.Blueprint.Core.Logging;
using Enigmatry.Entry.Blueprint.Domain.Auditing;
using Enigmatry.Entry.Blueprint.Domain.Identity;
using Enigmatry.Entry.Blueprint.Domain.Users.DomainEvents;
using Enigmatry.Entry.Core;
using FakeItEasy;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class AuditableDomainEventNotificationHandlerFixture
{
    private IAuditEventWriter _writer = null!;

    [SetUp]
    public void SetUp() => _writer = A.Fake<IAuditEventWriter>();

    [Test]
    public async Task PrivilegedEventFailsWhenTheAuditWriteFails()
    {
        A.CallTo(() => _writer.WriteAsync(A<AuditEvent>._, A<CancellationToken>._))
            .Throws(new InvalidOperationException("Ingestion unavailable."));
        var handler = CreateHandler<UserUpdatedDomainEvent>(out _);

        await Should.ThrowAsync<InvalidOperationException>(() =>
            handler.Handle(new UserUpdatedDomainEvent("john.doe@example.com"), CancellationToken.None));
    }

    [Test]
    public async Task OtherEventsAreWrittenToTheSecurityLoggerOnly()
    {
        var handler = CreateHandler<UnprivilegedDomainEvent>(out var logger);

        await handler.Handle(new UnprivilegedDomainEvent(), CancellationToken.None);

        A.CallTo(() => logger.LogSecurityInformation(A<string>._, A<object?[]>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _writer.WriteAsync(A<AuditEvent>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    private AuditableDomainEventNotificationHandler<T> CreateHandler<T>(out ISecurityLogger<AuditableDomainEventNotificationHandler<T>> logger)
        where T : AuditableDomainEvent
    {
        logger = A.Fake<ISecurityLogger<AuditableDomainEventNotificationHandler<T>>>();
        return new AuditableDomainEventNotificationHandler<T>(logger, _writer, A.Fake<ICurrentUserProvider>(), A.Fake<ITimeProvider>());
    }

    public sealed record UnprivilegedDomainEvent() : AuditableDomainEvent("Unprivileged")
    {
        public override object AuditPayload => new { };
    }
}
