// Models/DTOs/Response/AdminUserDetailsDto.cs
namespace Backend.Models.DTOs.Response;

public sealed record AdminUserCourseSummaryDto(
    uint Id,
    string Title,
    uint CompletedLessons,
    uint TotalLessons,
    decimal ProgressPercent);

// Detail uživatele v administraci: GET /api/admin/users/{userId}
public sealed record AdminUserDetailsDto(
    uint Id,
    string Username,
    string Email,
    string Role,
    int EnrollmentCount,
    int LessonProgressCount,
    int QuizAttemptCount,
    int ActiveSessionCount,
    AdminSessionResponseDto[] Sessions,
    AdminUserCourseSummaryDto[] EnrolledCourses);