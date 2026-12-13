using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public record UserResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Username,
    [property: Filterable] [property: Sortable] string Email,
    [property: Filterable] [property: Sortable] string Role,
    [property: Filterable] [property: Sortable] int EnrollmentCount,
    [property: Filterable] [property: Sortable] int ActiveSessionCount);

public sealed record UserCourseResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Title,
    string ShortDescription,
    CourseInstructorResponseDto[] Instructors,
    [property: Filterable] [property: Sortable] uint CompletedLessons,
    [property: Filterable] [property: Sortable] uint TotalLessons,
    [property: Filterable] [property: Sortable] decimal ProgressPercent,
    uint? NextLessonId,
    string? NextLessonTitle);

public sealed record UserLessonProgressResponseDto(
    [property: Filterable] [property: Sortable] uint LessonId,
    [property: Filterable] [property: Sortable] string LessonTitle,
    [property: Filterable] [property: Sortable] uint SectionId,
    [property: Filterable] [property: Sortable] uint CourseId,
    [property: Filterable] [property: Sortable] bool IsCompleted,
    [property: Filterable] [property: Sortable] DateTime? CompletedAtUtc);