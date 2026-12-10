using Enigmatry.Entry.Blueprint.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.HealthChecks;

[Category("unit")]
public class HealthChecksTokenFixture
{
    [Test]
    public void GivenTokenAuthorizationEnabledAndEmptyToken_WhenEnsuringToken_Throws()
    {
        var configuration = CreateConfiguration(tokenAuthorizationEnabled: true, requiredToken: "");

        Should.Throw<InvalidOperationException>(configuration.EnsureHealthChecksTokenIsSet);
    }

    [Test]
    public void GivenTokenAuthorizationEnabledAndToken_WhenEnsuringToken_DoesNotThrow()
    {
        var configuration = CreateConfiguration(tokenAuthorizationEnabled: true, requiredToken: "a-token");

        Should.NotThrow(configuration.EnsureHealthChecksTokenIsSet);
    }

    [Test]
    public void GivenTokenAuthorizationDisabledAndEmptyToken_WhenEnsuringToken_DoesNotThrow()
    {
        var configuration = CreateConfiguration(tokenAuthorizationEnabled: false, requiredToken: "");

        Should.NotThrow(configuration.EnsureHealthChecksTokenIsSet);
    }

    private static IConfiguration CreateConfiguration(bool tokenAuthorizationEnabled, string requiredToken) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "HealthChecks:TokenAuthorizationEnabled", tokenAuthorizationEnabled.ToString() },
                { "HealthChecks:RequiredToken", requiredToken }
            })
            .Build();
}
