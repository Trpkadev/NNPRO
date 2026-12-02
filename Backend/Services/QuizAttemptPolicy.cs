using Backend.Configuration;
using Backend.Models.Entities;

namespace Backend.Services;

public static class QuizAttemptPolicy {
    public static bool IsExpired(
        DateTime startedAtUtc,
        uint? timeLimitSeconds,
        DateTime nowUtc,
        Config config)
    {
        if (!timeLimitSeconds.HasValue)
            return false;

        return startedAtUtc.AddSeconds(timeLimitSeconds.Value + config.NetworkDelayToleranceSeconds) <= nowUtc;
    }

    public static void CloseAsExpired(QuizAttempt attempt, DateTime closedAtUtc)
    {
        attempt.SubmittedAtUtc = closedAtUtc;
        attempt.ScorePercent = 0m;
        attempt.IsPassed = false;
    }

    public static void Start(QuizAttempt attempt, DateTime startedAtUtc)
    {
        attempt.StartedAtUtc = startedAtUtc;
        attempt.SubmittedAtUtc = null;
        attempt.ScorePercent = 0m;
        attempt.IsPassed = false;
    }
}
