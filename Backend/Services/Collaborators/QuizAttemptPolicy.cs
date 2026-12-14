using System.Linq.Expressions;
using Backend.Configuration;
using Backend.Models.Entities;

namespace Backend.Services.Collaborators;

public static class QuizAttemptPolicy {
    public static Expression<Func<QuizAttempt, bool>> ExpiredAt(DateTime nowUtc, ushort networkDelayToleranceSeconds) => attempt => attempt.Quiz.TimeLimitSeconds.HasValue && attempt.StartedAtUtc.AddSeconds((double)attempt.Quiz.TimeLimitSeconds.Value + networkDelayToleranceSeconds) <= nowUtc;

    public static bool IsExpired(DateTime startedAtUtc, uint? timeLimitSeconds, DateTime nowUtc, BackgroundJobsOptions config)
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