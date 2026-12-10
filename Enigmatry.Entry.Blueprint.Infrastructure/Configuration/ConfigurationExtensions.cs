using Enigmatry.Entry.Blueprint.Core.Settings;
using Microsoft.Extensions.Configuration;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Configuration;

public static class ConfigurationExtensions
{
    public static AppSettings ReadAppSettings(this IConfiguration configuration) => configuration.ReadSettingsSection<AppSettings>("App");

    public static KeyVaultSettings ReadKeyVaultSettings(this IConfiguration configuration) =>
        configuration.ReadSettingsSection<KeyVaultSettings>(KeyVaultSettings.SectionName);

    // An empty token makes the health check endpoint anonymous.
    public static void EnsureHealthChecksTokenIsSet(this IConfiguration configuration)
    {
        if (configuration.GetValue<bool>("HealthChecks:TokenAuthorizationEnabled")
            && String.IsNullOrWhiteSpace(configuration.GetValue<string>("HealthChecks:RequiredToken")))
        {
            throw new InvalidOperationException(
                "Configuration value 'HealthChecks:RequiredToken' is empty while 'HealthChecks:TokenAuthorizationEnabled' is true. " +
                "Store the token in the environment's Key Vault as secret 'HealthChecks--RequiredToken'.");
        }
    }

    public static T ReadSettingsSection<T>(this IConfiguration configuration, string sectionName)
    {
        var sectionSettings = configuration.GetSection(sectionName).Get<T>();
        return sectionSettings == null
            ? throw new InvalidOperationException($"Section is missing from configuration. Section Name: {sectionName}")
            : sectionSettings;
    }
}
