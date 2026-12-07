using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class AttempterAnswer : IValidatableObject {
    public uint Id { get; set; }

    public uint QuizAttemptId { get; set; }
    public QuizAttempt QuizAttempt { get; set; } = null!;

    public uint QuestionId { get; set; }
    public Question Question { get; set; } = null!;

    public uint[]? SelectedOptionIds { get; set; }

    public bool IsFullyCorrect { get; set; }

    [Range(0, ushort.MaxValue)]
    public ushort AwardedPoints { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SelectedOptionIds is { Length: > 0 })
        {
            if (SelectedOptionIds.Length > Question.MaxAnswerOptionsCount)
                yield return new ValidationResult(Resources.ErrorAttempterAnswerTooManyOptions, [nameof(SelectedOptionIds)]);

            if (SelectedOptionIds.Any(id => id == 0))
                yield return new ValidationResult(Resources.ErrorAttempterAnswerInvalidOptionForQuestion, [nameof(SelectedOptionIds)]);

            if (SelectedOptionIds.Distinct().Count() != SelectedOptionIds.Length)
                yield return new ValidationResult(Resources.ErrorAttempterAnswerDuplicateOptions, [nameof(SelectedOptionIds)]);
        }

        if (QuizAttempt?.QuizId > 0 && Question?.QuizId > 0 && QuizAttempt.QuizId != Question.QuizId)
            yield return new ValidationResult(Resources.ErrorAttempterAnswerQuestionMismatchQuiz, [nameof(QuizAttemptId), nameof(QuestionId)]);

        if (AwardedPoints > Question?.Points)
            yield return new ValidationResult(Resources.ErrorAttempterAnswerAwardedPointsInvalid, [nameof(AwardedPoints)]);

        if (Question?.Points is > 0 && IsFullyCorrect != (AwardedPoints == Question.Points))
            yield return new ValidationResult(Resources.ErrorAttempterAnswerAwardedPointsInvalid, [nameof(IsFullyCorrect), nameof(AwardedPoints)]);

        if (Question?.Type is QuestionType.SingleChoice or QuestionType.TrueFalse && SelectedOptionIds is { Length: > 1 })
            yield return new ValidationResult(Resources.ErrorAttempterAnswerSingleChoiceMaxOneOption, [nameof(SelectedOptionIds)]);

        if (!(Question?.AnswerOptions.Count > 0) || SelectedOptionIds is not { Length: > 0 })
            yield break;

        var validOptionIds = Question.AnswerOptions.Select(x => x.Id).ToHashSet();
        if (SelectedOptionIds.Any(id => !validOptionIds.Contains(id)))
            yield return new ValidationResult(Resources.ErrorAttempterAnswerInvalidOptionForQuestion, [nameof(SelectedOptionIds)]);
    }
}