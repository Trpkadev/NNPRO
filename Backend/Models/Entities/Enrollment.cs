using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class Enrollment : IValidatableObject {
    public uint Id { get; set; }

    [Range(1, uint.MaxValue)]
    public uint StudentId { get; set; }

    public User Student { get; set; } = null!;

    [Range(1, uint.MaxValue)]
    public uint CourseId { get; set; }

    public Course Course { get; set; } = null!;

    public DateTime EnrolledAtUtc { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (EnrolledAtUtc == default)
            yield return new ValidationResult(Resources.ValidationEnrollmentEnrolledAtRequired, [nameof(EnrolledAtUtc)]);

        if (Course?.Instructors.Any(x => x.Id == StudentId) == true)
            yield return new ValidationResult(Resources.ValidationEnrollmentInstructorCannotEnroll, [nameof(StudentId), nameof(CourseId)]);
    }
}