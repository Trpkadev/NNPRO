using Backend.Configuration;
using Backend.Models.Entities;
using Backend.Services.Collaborators;

namespace Backend.UnitTests.Services.Collaborators;

public sealed class QuizAttemptPolicyAndShufflerTests {
    [Fact]
    public void QuizAttemptPolicy_IsExpiredAndExpiredAt_RespectTimeLimitAndTolerance()
    {
        var started = new DateTime(2026, 4, 1, 12, 0, 0, DateTimeKind.Utc);
        var config = new Config { NetworkDelayToleranceSeconds = 5 };

        // No time limit never expires
        QuizAttemptPolicy.IsExpired(started, null, started.AddHours(10), config).ShouldBeFalse();

        // Limit 60s + 5s tolerance = 65s
        QuizAttemptPolicy.IsExpired(started, 60, started.AddSeconds(64), config).ShouldBeFalse();
        QuizAttemptPolicy.IsExpired(started, 60, started.AddSeconds(65), config).ShouldBeTrue();
        QuizAttemptPolicy.IsExpired(started, 60, started.AddSeconds(66), config).ShouldBeTrue();

        var predicate = QuizAttemptPolicy.ExpiredAt(started.AddSeconds(65), 5).Compile();
        predicate(new QuizAttempt { StartedAtUtc = started, Quiz = new Quiz { TimeLimitSeconds = null } }).ShouldBeFalse();
        predicate(new QuizAttempt { StartedAtUtc = started, Quiz = new Quiz { TimeLimitSeconds = 61 } }).ShouldBeFalse();
        predicate(new QuizAttempt { StartedAtUtc = started, Quiz = new Quiz { TimeLimitSeconds = 60 } }).ShouldBeTrue();
    }

    [Fact]
    public void QuizAttemptPolicy_StartAndCloseAsExpired_MutateStateCorrectly()
    {
        var start = new DateTime(2026, 4, 1, 12, 0, 0, DateTimeKind.Utc);
        var closed = start.AddMinutes(10);
        var attempt = new QuizAttempt { ScorePercent = 88m, IsPassed = true, SubmittedAtUtc = start };

        QuizAttemptPolicy.Start(attempt, start);
        attempt.StartedAtUtc.ShouldBe(start);
        attempt.SubmittedAtUtc.ShouldBeNull();
        attempt.ScorePercent.ShouldBe(0m);
        attempt.IsPassed.ShouldBeFalse();

        attempt.ScorePercent = 99m;
        attempt.IsPassed = true;
        QuizAttemptPolicy.CloseAsExpired(attempt, closed);
        attempt.SubmittedAtUtc.ShouldBe(closed);
        attempt.ScorePercent.ShouldBe(0m);
        attempt.IsPassed.ShouldBeFalse();
    }

    [Fact]
    public void QuizShuffler_OrderQuestionsAndOptions_IsDeterministicAndMatchesQueryableAndEnumerable()
    {
        var shuffler = new QuizShuffler();
        var items = Enumerable.Range(1, 15).Select(i => new Question { Id = (uint)i }).ToList();

        var fromEnumerable1 = shuffler.OrderQuestions(items, q => q.Id, shuffleKey: 42).Select(q => q.Id).ToArray();
        var fromEnumerable2 = shuffler.OrderQuestions(items, q => q.Id, shuffleKey: 42).Select(q => q.Id).ToArray();
        var fromQueryable = shuffler.OrderQuestions(items.AsQueryable(), q => q.Id, shuffleKey: 42).Select(q => q.Id).ToArray();
        var differentKey = shuffler.OrderQuestions(items, q => q.Id, shuffleKey: 43).Select(q => q.Id).ToArray();

        fromEnumerable1.ShouldBe(fromEnumerable2);
        fromQueryable.ShouldBe(fromEnumerable1);
        differentKey.ShouldNotBe(fromEnumerable1);
        fromEnumerable1.OrderBy(id => id).ShouldBe(items.Select(q => q.Id));

        var optEnumerable = shuffler.OrderOptions(items, q => q.Id, shuffleKey: 42, questionId: 7).Select(q => q.Id).ToArray();
        var optQueryable = shuffler.OrderOptions(items.AsQueryable(), q => q.Id, shuffleKey: 42, questionId: 7).Select(q => q.Id).ToArray();
        var optOtherQuestion = shuffler.OrderOptions(items, q => q.Id, shuffleKey: 42, questionId: 50).Select(q => q.Id).ToArray();

        optQueryable.ShouldBe(optEnumerable);
        optOtherQuestion.ShouldNotBe(optEnumerable);
    }
}
