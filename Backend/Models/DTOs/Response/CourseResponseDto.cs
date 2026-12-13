using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record CourseInstructorResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Username { get; init; }
    [Filterable] [Sortable] public required string Email { get; init; }
}

public record CourseResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Title { get; init; }
    public required string Description { get; init; }
    public required bool HasAccess { get; init; }
    public required CourseInstructorResponseDto[] Instructors { get; init; }
    [Filterable] [Sortable] public required int EnrolledStudentsCount { get; init; }
    [Filterable] [Sortable] public required int SectionsCount { get; init; }
    [Filterable] [Sortable] public required int LessonsCount { get; init; }
}

public sealed record CourseDetailResponseDto {
    public required uint Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required bool HasAccess { get; init; }
    public required CourseInstructorResponseDto[] Instructors { get; init; }
    public required SectionDetailResponseDto[] Sections { get; init; }
    public required uint CompletedLessons { get; init; }
    public required uint TotalLessons { get; init; }
    public required decimal ProgressPercent { get; init; }
}

public record CourseThumbnailResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Title { get; init; }
    public required string ShortDescription { get; init; }
    public required bool HasAccess { get; init; }
    public required bool IsEnrolled { get; init; }
    public required CourseInstructorResponseDto[] Instructors { get; init; }
    [Filterable] [Sortable] public required uint TotalLessons { get; init; }
    [Filterable] [Sortable] public required uint CompletedLessons { get; init; }
    [Filterable] [Sortable] public required decimal ProgressPercent { get; init; }
    public required bool NeedsAccessKey { get; init; }
}