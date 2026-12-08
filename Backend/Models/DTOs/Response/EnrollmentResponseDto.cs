// Models/DTOs/Response/EnrollmentResponseDto.cs
namespace Backend.Models.DTOs.Response;

// Seznam studentů v kurzu: GET /api/enrollments/{courseId}
public sealed record EnrolledStudentResponseDto(
    uint Id,
    string Username,
    string Email,
    DateTime EnrolledAtUtc,
    uint CompletedLessons,
    uint TotalLessons,
    decimal ProgressPercent);