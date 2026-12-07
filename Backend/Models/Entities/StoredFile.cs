using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public sealed class StoredFile : IValidatableObject {
    public const ushort MaxFileNameLength = 255;
    public const ushort MaxContentTypeLength = 128;

    public uint Id { get; init; }

    [Required]
    [MaxLength(255)]
    public string StoragePath { get; init; } = string.Empty;

    [Required]
    [MaxLength(MaxFileNameLength)]
    public string FileName { get; init; } = string.Empty;

    [Required]
    [MaxLength(MaxContentTypeLength)]
    public string ContentType { get; init; } = string.Empty;

    [Range(1, long.MaxValue)]
    public long SizeBytes { get; init; }

    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
    public DateTime? DeletedAtUtc { get; set; }

    [Range(1, uint.MaxValue)]
    public uint OwnerId { get; init; }

    public User Owner { get; init; } = null!;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CreatedAtUtc == default)
            yield return new ValidationResult(Resources.ValidationStoredFileCreatedAtRequired, [nameof(CreatedAtUtc)]);

        if (DeletedAtUtc.HasValue && DeletedAtUtc.Value < CreatedAtUtc)
            yield return new ValidationResult(Resources.ValidationStoredFileDeletedBeforeCreated, [nameof(CreatedAtUtc), nameof(DeletedAtUtc)]);
    }
}