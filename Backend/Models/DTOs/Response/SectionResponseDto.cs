using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public record SectionResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Title,
    [property: Filterable] [property: Sortable] ushort Order,
    [property: Filterable] [property: Sortable] uint CourseId,
    [property: Filterable] [property: Sortable] uint TotalLessons,
    [property: Filterable] [property: Sortable] uint CompletedLessons);

public sealed record SectionDetailResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Title,
    [property: Filterable] [property: Sortable] ushort Order,
    [property: Filterable] [property: Sortable] uint CourseId,
    [property: Filterable] [property: Sortable] uint TotalLessons,
    [property: Filterable] [property: Sortable] uint CompletedLessons,
    LessonSummaryResponseDto[] Lessons,
    QuizSummaryResponseDto[] Quizzes);