using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class Course : IValidatableObject {
    public uint Id { get; set; }

    [Required]
    [MaxLength(128)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(1024)]
    public string Description { get; set; } = string.Empty;

    [MaxLength(128)]
    public string? AccessKey { get; set; }

    public ICollection<User> Instructors { get; set; } = [];
    public ICollection<Section> Sections { get; set; } = [];
    public ICollection<Enrollment> Enrollments { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AccessKey is not null && string.IsNullOrWhiteSpace(AccessKey))
            yield return new ValidationResult(Resources.ValidationCourseAccessKeyWhitespace, [nameof(AccessKey)]);

        if (Instructors.Any(x => x.Role == UserRole.Student))
            yield return new ValidationResult(Resources.ValidationUserStudentCannotTeachCourses, [nameof(Instructors)]);

        if (Instructors.Count <= 1)
            yield break;

        var instructorIds = Instructors
            .Where(x => x.Id != 0)
            .Select(x => x.Id)
            .ToList();

        if (instructorIds.Distinct().Count() != instructorIds.Count)
            yield return new ValidationResult(Resources.ValidationCourseDuplicateInstructors, [nameof(Instructors)]);
    }
}