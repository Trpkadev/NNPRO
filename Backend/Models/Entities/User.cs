using System.ComponentModel.DataAnnotations;

namespace Backend.Models.Entities;

public class User : IValidatableObject {
    public uint Id { get; set; }

    [Required]
    [MinLength(3)]
    [MaxLength(32)]
    [RegularExpression(@"^[a-zA-Z0-9._-]+$")]
    public string Username { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(128)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string PasswordHash { get; set; } = string.Empty;

    [EnumDataType(typeof(UserRole))]
    public UserRole Role { get; set; } = UserRole.Student;

    public ICollection<Course> TeachingCourses { get; set; } = [];
    public ICollection<Enrollment> Enrollments { get; set; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
    public ICollection<StudentLessonProgress> LessonProgresses { get; set; } = [];
    public ICollection<QuizAttempt> QuizAttempts { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Role == UserRole.Student && TeachingCourses.Count > 0)
            yield return new ValidationResult(Resources.ValidationUserStudentCannotTeachCourses, [nameof(Role), nameof(TeachingCourses)]);
    }
}