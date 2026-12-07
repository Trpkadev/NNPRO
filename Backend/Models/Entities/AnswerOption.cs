using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class AnswerOption : IValidatableObject {
    public uint Id { get; set; }

    [Required]
    [MaxLength(1024)]
    public string Text { get; set; } = string.Empty;

    [Range(1, uint.MaxValue)]
    public uint? ImageId { get; set; }

    public StoredFile? Image { get; set; }

    public bool IsCorrect { get; set; }

    public uint QuestionId { get; set; }
    public Question Question { get; set; } = null!;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Image is null)
            yield break;

        if (Image.DeletedAtUtc.HasValue)
            yield return new ValidationResult(Resources.ErrorAnswerOptionImageDeleted, [nameof(ImageId), nameof(Image)]);

        if (!Image.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            yield return new ValidationResult(Resources.ErrorAnswerOptionImageInvalidType, [nameof(ImageId), nameof(Image)]);
    }
}