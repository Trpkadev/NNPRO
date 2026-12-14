using Backend.Configuration;

namespace Backend.Tests;

public class ScaffoldTests {
    [Fact]
    public void Can_reference_Backend_project()
    {
        var config = new BackgroundJobsOptions {
            NetworkDelayToleranceSeconds = 5,
            QuizAttemptCleanupIntervalSeconds = 0,
            FileCleanupIntervalSeconds = 0,
            QuizAttemptCleanupBatchSize = 0,
            RefreshTokenCleanupIntervalSeconds = 0
        };

        Assert.Equal((ushort)5, config.NetworkDelayToleranceSeconds);
    }
}