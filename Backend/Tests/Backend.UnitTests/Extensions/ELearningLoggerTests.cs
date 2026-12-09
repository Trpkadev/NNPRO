using Backend.Extensions;
using Microsoft.Extensions.Logging;

namespace Backend.UnitTests.Extensions;

public sealed class ELearningLoggerTests {
    [Fact]
    public async Task ELearningLogger_FormatsSanitizesNewlinesIncludesScopesAndFlushesToFile()
    {
        string tempLogDir = Path.Combine(Path.GetTempPath(), $"nnpro-logger-test-{Guid.NewGuid():N}");
        using var writer = new StringWriter();

        try
        {
            await using (var provider = new ELearningLoggerProvider(writer, tempLogDir))
            {
                var logger = provider.CreateLogger("Test.Category");

                logger.IsEnabled(LogLevel.None).ShouldBeFalse();
                logger.IsEnabled(LogLevel.Information).ShouldBeTrue();

                using (logger.BeginScope("RequestId=abc\r\ninjected"))
                {
                    logger.LogInformation(new EventId(7, "TestEvt"), "User {UserId} logged\nin", 42);
                }

                // Exception-only log (empty message)
                logger.LogError(new InvalidOperationException("Boom"), "");
            }

            string consoleOutput = writer.ToString();
            consoleOutput.ShouldContain("[INF]");
            consoleOutput.ShouldContain("(7) Test.Category: User 42 logged\\nin");
            consoleOutput.ShouldContain("Scopes: RequestId=abc\\r\\ninjected");
            consoleOutput.ShouldContain("UserId=42");
            consoleOutput.ShouldNotContain("{OriginalFormat}");
            consoleOutput.ShouldContain("[ERR]");
            consoleOutput.ShouldContain("InvalidOperationException: Boom");

            string[] logFiles = Directory.GetFiles(tempLogDir, "*.log");
            logFiles.ShouldHaveSingleItem();
            string fileContent = await File.ReadAllTextAsync(logFiles[0]);
            fileContent.ShouldContain("User 42 logged\\nin");
            fileContent.ShouldContain("InvalidOperationException: Boom");
        }
        finally
        {
            if (Directory.Exists(tempLogDir))
                Directory.Delete(tempLogDir, recursive: true);
        }
    }
}
