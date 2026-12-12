using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Serilog.Extensions.Logging.File.Tests;

public class FileLoggerExtensionsTests
{
    [Fact]
    public void ConfiguredLevelsAreParsedCaseInsensitively()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Serilog.Extensions.Logging.File.Tests", Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(folder);

        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["PathFormat"] = Path.Combine(folder, "log-{Date}.txt"),
                    ["OutputTemplate"] = "{Message}{NewLine}",
                    ["LogLevel:Default"] = "warning",
                    ["LogLevel:Microsoft"] = "error"
                })
                .Build();

            using (var loggerFactory = LoggerFactory.Create(builder => builder.AddFile(configuration)))
            {
                var application = loggerFactory.CreateLogger("Application");
                application.LogInformation("application-information");
                application.LogWarning("application-warning");

                var framework = loggerFactory.CreateLogger("Microsoft.Hosting");
                framework.LogWarning("framework-warning");
                framework.LogError("framework-error");
            }

            var logFile = Assert.Single(Directory.GetFiles(folder));
            var lines = System.IO.File.ReadAllLines(logFile);
            Assert.Equal(new[] { "application-warning", "framework-error" }, lines);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
