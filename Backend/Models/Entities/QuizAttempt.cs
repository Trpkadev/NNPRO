using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class QuizAttempt : IValidatableObject {
    public uint Id { get; set; }

    [Range(1, uint.MaxValue)]
    public uint QuizId { get; set; }

    public Quiz Quiz { get; set; } = null!;

    [Range(1, uint.MaxValue)]
    public uint AttempterId { get; set; }

    public User Attempter { get; set; } = null!;

    public DateTime StartedAtUtc { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }

    [Range(0, 100)]
    public decimal ScorePercent { get; set; }

    public bool IsPassed { get; set; }

    public ICollection<AttempterAnswer> AttempterAnswers { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartedAtUtc == default)
            yield return new ValidationResult(Resources.ValidationQuizAttemptStartedAtRequired, [nameof(StartedAtUtc)]);

        if (SubmittedAtUtc.HasValue && SubmittedAtUtc.Value < StartedAtUtc)
            yield return new ValidationResult(Resources.ValidationQuizAttemptSubmissionBeforeStart, [nameof(StartedAtUtc), nameof(SubmittedAtUtc)]);

        if (!SubmittedAtUtc.HasValue && (ScorePercent != 0 || IsPassed))
            yield return new ValidationResult(Resources.ValidationUnsubmittedQuizAttemptMustNotHaveResult, [nameof(SubmittedAtUtc), nameof(ScorePercent), nameof(IsPassed)]);

        if (SubmittedAtUtc.HasValue && Quiz?.PassingThresholdPercent is {} threshold && IsPassed != ScorePercent >= threshold)
            yield return new ValidationResult(Resources.ValidationQuizAttemptIsPassedMismatch, [nameof(ScorePercent), nameof(IsPassed)]);

        if (AttempterAnswers.Count > 1)
        {
            var questionIds = AttempterAnswers
                .Where(x => x.QuestionId != 0)
                .Select(x => x.QuestionId)
                .ToList();

            if (questionIds.Distinct().Count() != questionIds.Count)
                yield return new ValidationResult(Resources.ValidationQuizAttemptDuplicateQuestionAnswers, [nameof(AttempterAnswers)]);
        }

        if (QuizId > 0 && AttempterAnswers.Any(x => x.Question?.QuizId is > 0 && x.Question.QuizId != QuizId))
            yield return new ValidationResult(Resources.ValidationQuizAttemptAnswerQuestionMismatchQuiz, [nameof(AttempterAnswers)]);
    }
}