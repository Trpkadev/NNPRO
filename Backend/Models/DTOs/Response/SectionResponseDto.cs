using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public record SectionResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Title { get; init; }
    [Filterable] [Sortable] public required ushort Order { get; init; }
    [Filterable] [Sortable] public required uint CourseId { get; init; }
    [Filterable] [Sortable] public required uint TotalLessons { get; init; }
    [Filterable] [Sortable] public required uint CompletedLessons { get; init; }
}

public sealed record SectionDetailResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Title { get; init; }
    [Filterable] [Sortable] public required ushort Order { get; init; }
    [Filterable] [Sortable] public required uint CourseId { get; init; }
    [Filterable] [Sortable] public required uint TotalLessons { get; init; }
    [Filterable] [Sortable] public required uint CompletedLessons { get; init; }
    public required LessonSummaryResponseDto[] Lessons { get; init; }
    public required QuizSummaryResponseDto[] Quizzes { get; init; }
}