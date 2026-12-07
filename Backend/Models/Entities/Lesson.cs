using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class Lesson : IValidatableObject {
    public const int MaxAttachmentsCount = 20;

    public uint Id { get; set; }

    [Required]
    [MaxLength(128)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [MaxLength(16_384)]
    public string Content { get; set; } = string.Empty;

    [Range(1, uint.MaxValue)]
    public uint? VideoId { get; set; }

    public StoredFile? Video { get; set; }

    [Range(0, ushort.MaxValue)]
    public ushort Order { get; set; }

    [Range(1, uint.MaxValue)]
    public uint SectionId { get; set; }

    public Section Section { get; set; } = null!;

    public ICollection<StoredFile> Attachments { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Video is not null)
        {
            if (Video.DeletedAtUtc.HasValue)
                yield return new ValidationResult(Resources.ErrorLessonVideoDeleted, [nameof(VideoId), nameof(Video)]);

            if (!Video.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
                yield return new ValidationResult(Resources.ErrorLessonVideoInvalidType, [nameof(VideoId), nameof(Video)]);
        }

        if (Attachments.Count > MaxAttachmentsCount)
            yield return new ValidationResult(Resources.ErrorLessonMaxAttachmentsExceeded, [nameof(Attachments)]);

        if (Attachments.Any(x => x.DeletedAtUtc.HasValue))
            yield return new ValidationResult(Resources.ErrorLessonAttachmentDeleted, [nameof(Attachments)]);

        if (Attachments.Count > 1)
        {
            var attachmentIds = Attachments
                .Where(x => x.Id != 0)
                .Select(x => x.Id)
                .ToList();

            if (attachmentIds.Distinct().Count() != attachmentIds.Count)
                yield return new ValidationResult(Resources.ErrorLessonDuplicateAttachments, [nameof(Attachments)]);
        }
    }
}