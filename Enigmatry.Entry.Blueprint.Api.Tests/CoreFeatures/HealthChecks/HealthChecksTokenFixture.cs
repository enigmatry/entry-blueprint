using Enigmatry.Entry.Blueprint.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures.HealthChecks;

[Category("unit")]
public class HealthChecksTokenFixture
{
    [Test]
    public void GivenEmptyToken_WhenEnsuringToken_Throws()
    {
        var configuration = CreateConfiguration(requiredToken: "");

        Should.Throw<InvalidOperationException>(configuration.EnsureHealthChecksTokenIsSet);
    }

    [Test]
    public void GivenToken_WhenEnsuringToken_DoesNotThrow()
    {
        var configuration = CreateConfiguration(requiredToken: "a-token");

        Should.NotThrow(configuration.EnsureHealthChecksTokenIsSet);
    }

    private static IConfiguration CreateConfiguration(string requiredToken) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { { "HealthChecks:RequiredToken", requiredToken } })
            .Build();
}
