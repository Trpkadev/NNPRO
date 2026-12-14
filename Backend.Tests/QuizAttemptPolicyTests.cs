using Backend.Configuration;
using Backend.Models.Entities;
using Backend.Services.Collaborators;

namespace Backend.Tests;

public class QuizAttemptPolicyTests {
    private static readonly DateTime Started = new(2026, 4, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly BackgroundJobsOptions Config = new() {
        NetworkDelayToleranceSeconds = 5,
        QuizAttemptCleanupIntervalSeconds = 30,
        FileCleanupIntervalSeconds = 3600,
        QuizAttemptCleanupBatchSize = 500,
        RefreshTokenCleanupIntervalSeconds = 86400
    };

    [Fact]
    public void IsExpired_respects_limit_and_tolerance()
    {
        Assert.False(QuizAttemptPolicy.IsExpired(Started, null, Started.AddHours(10), Config));

        Assert.False(QuizAttemptPolicy.IsExpired(Started, 60, Started.AddSeconds(64), Config));
        Assert.True(QuizAttemptPolicy.IsExpired(Started, 60, Started.AddSeconds(65), Config));
        Assert.True(QuizAttemptPolicy.IsExpired(Started, 60, Started.AddSeconds(66), Config));
    }

    [Fact]
    public void ExpiredAt_predicate_matches_same_rules()
    {
        var predicate = QuizAttemptPolicy.ExpiredAt(Started.AddSeconds(65), 5).Compile();

        Assert.False(predicate(new QuizAttempt {
            StartedAtUtc = Started,
            Quiz = new Quiz { TimeLimitSeconds = null }
        }));
        Assert.False(predicate(new QuizAttempt {
            StartedAtUtc = Started,
            Quiz = new Quiz { TimeLimitSeconds = 61 }
        }));
        Assert.True(predicate(new QuizAttempt {
            StartedAtUtc = Started,
            Quiz = new Quiz { TimeLimitSeconds = 60 }
        }));
    }

    [Fact]
    public void Start_and_CloseAsExpired_reset_scoring_state()
    {
        var attempt = new QuizAttempt {
            ScorePercent = 88m,
            IsPassed = true,
            SubmittedAtUtc = Started
        };

        QuizAttemptPolicy.Start(attempt, Started);
        Assert.Equal(Started, attempt.StartedAtUtc);
        Assert.Null(attempt.SubmittedAtUtc);
        Assert.Equal(0m, attempt.ScorePercent);
        Assert.False(attempt.IsPassed);

        attempt.ScorePercent = 99m;
        attempt.IsPassed = true;
        var closed = Started.AddMinutes(10);
        QuizAttemptPolicy.CloseAsExpired(attempt, closed);

        Assert.Equal(closed, attempt.SubmittedAtUtc);
        Assert.Equal(0m, attempt.ScorePercent);
        Assert.False(attempt.IsPassed);
    }
}