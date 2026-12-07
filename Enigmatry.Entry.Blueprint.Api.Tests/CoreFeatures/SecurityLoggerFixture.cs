using Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Enigmatry.Entry.Blueprint.Api.Tests.CoreFeatures;

[Category("unit")]
public class SecurityLoggerFixture
{
    private string _logFileName = null!;

    private static string LogDirectory => TestContext.CurrentContext.WorkDirectory;

    [SetUp]
    public void SetUp() => _logFileName = $"security-{Guid.NewGuid():N}-";

    [TearDown]
    public void TearDown()
    {
        foreach (var file in WrittenLogFiles())
        {
            File.Delete(file);
        }
    }

    [Test]
    public async Task EventsAreWrittenToTheDailyRollingSinkFromTheSecuritySerilogSectionWithSourceContext()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "SecuritySerilog:MinimumLevel:Default", "Debug" },
                { "SecuritySerilog:WriteTo:0:Name", "File" },
                { "SecuritySerilog:WriteTo:0:Args:path", Path.Combine(LogDirectory, $"{_logFileName}.log") },
                { "SecuritySerilog:WriteTo:0:Args:rollingInterval", "Day" },
                { "SecuritySerilog:WriteTo:0:Args:retainedFileCountLimit", null },
                { "SecuritySerilog:WriteTo:0:Args:retainedFileTimeLimit", "90.00:00:00" },
                { "SecuritySerilog:WriteTo:0:Args:outputTemplate", "[{Level}] [{SourceContext}] {Message}{NewLine}" }
            })
            .Build();

        using (var serilogLogger = new SecuritySerilogLogger(configuration))
        {
            var logger = new SecurityLogger<SecurityLoggerFixture>(serilogLogger);
            logger.LogSecurityWarning("User {UserId} was denied access.", 42);
        }

        var logFile = WrittenLogFiles().ShouldHaveSingleItem();
        Path.GetFileName(logFile).ShouldMatch($@"^{_logFileName}\d{{8}}\.log$");
        var content = await File.ReadAllTextAsync(logFile);
        content.ShouldContain($"[Warning] [{typeof(SecurityLoggerFixture).FullName}] User 42 was denied access.");
    }

    [Test]
    public void WithoutSecuritySerilogSectionLoggingIsSilent()
    {
        var configuration = new ConfigurationBuilder().Build();

        using var serilogLogger = new SecuritySerilogLogger(configuration);
        var logger = new SecurityLogger<SecurityLoggerFixture>(serilogLogger);
        var act = () => logger.LogSecurityInformation("Nothing is persisted.");

        act.ShouldNotThrow();
        WrittenLogFiles().ShouldBeEmpty();
    }

    private string[] WrittenLogFiles() => Directory.GetFiles(LogDirectory, $"{_logFileName}*");
}
