using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class Question : IValidatableObject {
    public const int MaxAnswerOptionsCount = 20;

    public uint Id { get; set; }

    [Required]
    [MaxLength(2048)]
    public string Text { get; set; } = string.Empty;

    [Range(1, uint.MaxValue)]
    public uint? ImageId { get; set; }

    public StoredFile? Image { get; set; }

    [EnumDataType(typeof(QuestionType))]
    public QuestionType Type { get; set; }

    [Range(1, ushort.MaxValue)]
    public ushort Points { get; set; }

    public uint QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;

    public ICollection<AnswerOption> AnswerOptions { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Image is not null)
        {
            if (Image.DeletedAtUtc.HasValue)
                yield return new ValidationResult(Resources.ErrorQuestionImageDeleted, [nameof(ImageId), nameof(Image)]);

            if (!Image.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                yield return new ValidationResult(Resources.ErrorQuestionImageInvalidType, [nameof(ImageId), nameof(Image)]);
        }

        switch (AnswerOptions.Count)
        {
            case 0:
                yield break;

            case > MaxAnswerOptionsCount:
                yield return new ValidationResult(Resources.ErrorQuestionMaxOptionsExceeded, [nameof(AnswerOptions)]);

                break;
        }

        var textComparer = Type == QuestionType.TrueFalse ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        bool hasDuplicates = AnswerOptions.Select(x => x.Text.Trim()).Distinct(textComparer).Count() != AnswerOptions.Count;
        if (hasDuplicates)
            yield return new ValidationResult(Resources.ErrorQuestionDuplicateAnswerOptions, [nameof(AnswerOptions)]);

        switch (Type)
        {
            case QuestionType.MultipleChoice:
                if (AnswerOptions.Count < 2)
                    yield return new ValidationResult(Resources.ErrorQuestionMultipleChoiceMinOptions, [nameof(AnswerOptions)]);

                if (!AnswerOptions.Any(x => x.IsCorrect))
                    yield return new ValidationResult(Resources.ErrorQuestionMultipleChoiceMinCorrectAnswers, [nameof(AnswerOptions)]);

                break;

            case QuestionType.SingleChoice:
                if (AnswerOptions.Count < 2)
                    yield return new ValidationResult(Resources.ErrorQuestionSingleChoiceMinOptions, [nameof(AnswerOptions)]);

                if (AnswerOptions.Count(x => x.IsCorrect) != 1)
                    yield return new ValidationResult(Resources.ErrorQuestionSingleChoiceExactOneCorrectAnswer, [nameof(AnswerOptions)]);

                break;

            case QuestionType.TrueFalse:
                if (AnswerOptions.Count != 2 || !AnswerOptions.Any(x => string.Equals(x.Text.Trim(), "TRUE", StringComparison.OrdinalIgnoreCase)) || !AnswerOptions.Any(x => string.Equals(x.Text.Trim(), "FALSE", StringComparison.OrdinalIgnoreCase)))
                    yield return new ValidationResult(Resources.ErrorQuestionTrueFalseOptionsInvalid, [nameof(AnswerOptions)]);

                if (AnswerOptions.Count(x => x.IsCorrect) != 1)
                    yield return new ValidationResult(Resources.ErrorQuestionTrueFalseExactOneCorrectAnswer, [nameof(AnswerOptions)]);

                break;

            default:
                yield return new ValidationResult(Resources.ErrorQuestionTypeInvalid, [nameof(Type)]);

                break;
        }
    }
}