using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.SecurityAudit;

[Category("unit")]
public class SecurityAuditServiceCollectionExtensionsFixture
{
    private const string Endpoint = "https://dcr.example.com";
    private const string DcrImmutableId = "dcr-1";

    [TestCase("", DcrImmutableId)]
    [TestCase("not-a-url", DcrImmutableId)]
    [TestCase("http://dcr.example.com", DcrImmutableId)]
    [TestCase(Endpoint, "")]
    public void IncompleteSettingsStopTheStartup(string endpoint, string dcrImmutableId) =>
        Should.Throw<InvalidOperationException>(() => Register(endpoint, dcrImmutableId, enabled: null));

    [TestCase(null, true)]
    [TestCase("false", false)]
    public void SinkIsRegisteredUnlessDisabled(string? enabled, bool expected)
    {
        var services = Register(Endpoint, DcrImmutableId, enabled);

        services.Any(service => service.ServiceType == typeof(SecurityAuditSink)).ShouldBe(expected);
    }

    private static IServiceCollection Register(string endpoint, string dcrImmutableId, string? enabled)
    {
        var settings = new Dictionary<string, string?>
        {
            ["SecurityAudit:IngestionEndpoint"] = endpoint,
            ["SecurityAudit:DcrImmutableId"] = dcrImmutableId
        };
        if (enabled != null)
        {
            settings["SecurityAudit:Enabled"] = enabled;
        }
        return new ServiceCollection().AppAddSecurityAudit(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }
}
