using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public record UserResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Username { get; init; }
    [Filterable] [Sortable] public required string Email { get; init; }
    [Filterable] [Sortable] public required string Role { get; init; }
    [Filterable] [Sortable] public required int EnrollmentCount { get; init; }
    [Filterable] [Sortable] public required int ActiveSessionCount { get; init; }
}

public sealed record UserCourseResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Title { get; init; }
    public required string ShortDescription { get; init; }
    public required CourseInstructorResponseDto[] Instructors { get; init; }
    [Filterable] [Sortable] public required uint CompletedLessons { get; init; }
    [Filterable] [Sortable] public required uint TotalLessons { get; init; }
    [Filterable] [Sortable] public required decimal ProgressPercent { get; init; }
    public required uint? NextLessonId { get; init; }
    public required string? NextLessonTitle { get; init; }
}

public sealed record UserLessonProgressResponseDto {
    [Filterable] [Sortable] public required uint LessonId { get; init; }
    [Filterable] [Sortable] public required string LessonTitle { get; init; }
    [Filterable] [Sortable] public required uint SectionId { get; init; }
    [Filterable] [Sortable] public required uint CourseId { get; init; }
    [Filterable] [Sortable] public required bool IsCompleted { get; init; }
    [Filterable] [Sortable] public required DateTime? CompletedAtUtc { get; init; }
}