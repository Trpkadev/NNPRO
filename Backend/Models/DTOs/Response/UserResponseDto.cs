// Models/DTOs/Response/UserResponseDto.cs
namespace Backend.Models.DTOs.Response;

// Tabulka uživatelů v administraci: GET /api/users
public record UserResponseDto(
    uint Id,
    string Username,
    string Email,
    string Role,
    int EnrollmentCount,
    int ActiveSessionCount);

// Zapsané kurzy studenta: GET /api/users/me/courses
public sealed record UserCourseResponseDto(
    uint Id,
    string Title,
    string ShortDescription,
    CourseInstructorResponseDto[] Instructors,
    uint CompletedLessons,
    uint TotalLessons,
    decimal ProgressPercent,
    uint? NextLessonId,
    string? NextLessonTitle);

public sealed record UserLessonProgressResponseDto(
    uint LessonId,
    string LessonTitle,
    uint SectionId,
    uint CourseId,
    bool IsCompleted,
    DateTime? CompletedAtUtc);