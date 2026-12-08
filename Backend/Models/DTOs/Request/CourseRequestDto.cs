using System.ComponentModel.DataAnnotations;
using Backend.Models.DTOs.Response;

namespace Backend.Models.DTOs.Request;

public abstract record CourseUpsertRequestDto(
    [Required] [MaxLength(128)] string Title,
    [Required] [MaxLength(1024)] string Description,
    [MaxLength(128)] string? AccessKey) : IValidatableObject {
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AccessKey is not null && string.IsNullOrWhiteSpace(AccessKey))
            yield return new ValidationResult(Resources.ValidationCourseAccessKeyWhitespace, [nameof(AccessKey)]);
    }
}

public sealed record CourseCreateRequestDto(
    [Required] [MaxLength(128)] string Title,
    [Required] [MaxLength(1024)] string Description,
    [MaxLength(128)] string? AccessKey) : CourseUpsertRequestDto(Title, Description, AccessKey);

public sealed record CourseUpdateRequestDto(
    [Required] [MaxLength(128)] string Title,
    [Required] [MaxLength(1024)] string Description,
    [MaxLength(128)] string? AccessKey) : CourseUpsertRequestDto(Title, Description, AccessKey);

public sealed record CourseUpdateInstructorsRequestDto(
    [Required] [MaxLength(50)] uint[] InstructorIds);

public sealed record CourseThumbnailRequestDto(
    [Range(10, 500)] ushort? MaxDescriptionLength) : RequestQuery {
    private static readonly HashSet<string> AllowedSortProperties = typeof(CourseThumbnailResponseDto).GetProperties().Where(p => !p.PropertyType.IsArray).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(SortBy))
            yield break;

        if (!AllowedSortProperties.Contains(SortBy))
            yield return new ValidationResult(string.Format(Resources.ValidationCourseSortPropertyInvalid, SortBy), [nameof(SortBy)]);
    }
}