using Backend.Configuration;

namespace Backend.Tests;

public class ScaffoldTests {
    [Fact]
    public void Can_reference_Backend_project()
    {
        BackgroundJobsOptions config = new() {
            NetworkDelayToleranceSeconds = 5,
            QuizAttemptCleanupIntervalSeconds = 30,
            FileCleanupIntervalSeconds = 3600,
            QuizAttemptCleanupBatchSize = 500,
            RefreshTokenCleanupIntervalSeconds = 86400
        };

        Assert.Equal((ushort)5, config.NetworkDelayToleranceSeconds);
    }
}