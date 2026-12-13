using Backend.Extensions;
using Microsoft.Extensions.Logging;

namespace Backend.Tests;

public class ELearningLoggerTests {

    [Fact]
    public async Task Logger_writes_sanitized_lines_to_console_and_file()
    {
        string tempLogDir = Path.Combine(Path.GetTempPath(), $"nnpro-logger-test-{Guid.NewGuid():N}");
        await using var writer = new StringWriter();

        try
        {
            await using (var provider = new ELearningLoggerProvider(new FixedClock(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero)), writer, tempLogDir))
            {
                var logger = provider.CreateLogger("Test.Category");

                Assert.False(logger.IsEnabled(LogLevel.None));
                Assert.True(logger.IsEnabled(LogLevel.Information));

                using (logger.BeginScope("RequestId=abc\r\ninjected"))
                {
 #pragma warning disable CA1873
                    logger.LogInformation(new EventId(7, "TestEvt"), "User {UserId} logged\nin", 42);
 #pragma warning restore CA1873
                }

 #pragma warning disable CA1873
                logger.LogError(new InvalidOperationException("Boom"), "");
 #pragma warning restore CA1873
            }

            string consoleOutput = writer.ToString();
            Assert.Contains("[INF]", consoleOutput);
            Assert.Contains("(7) Test.Category: User 42 logged\\nin", consoleOutput);
            Assert.Contains("Scopes: RequestId=abc\\r\\ninjected", consoleOutput);
            Assert.Contains("UserId=42", consoleOutput);
            Assert.DoesNotContain("{OriginalFormat}", consoleOutput);
            Assert.Contains("[ERR]", consoleOutput);
            Assert.Contains("InvalidOperationException: Boom", consoleOutput);

            string[] logFiles = Directory.GetFiles(tempLogDir, "*.log");
            string item = Assert.Single(logFiles);
            string fileContent = await File.ReadAllTextAsync(item, TestContext.Current.CancellationToken);
            Assert.Contains("User 42 logged\\nin", fileContent);
            Assert.Contains("InvalidOperationException: Boom", fileContent);
        }
        finally
        {
            if (Directory.Exists(tempLogDir))
                Directory.Delete(tempLogDir, true);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider {
        public override DateTimeOffset GetUtcNow() => now;
    }
}