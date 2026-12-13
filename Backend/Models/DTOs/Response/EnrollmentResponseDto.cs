using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record EnrolledStudentResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Username { get; init; }
    [Filterable] [Sortable] public required string Email { get; init; }
    [Filterable] [Sortable] public required DateTime EnrolledAtUtc { get; init; }
    [Filterable] [Sortable] public required uint CompletedLessons { get; init; }
    [Filterable] [Sortable] public required uint TotalLessons { get; init; }
    [Filterable] [Sortable] public required decimal ProgressPercent { get; init; }
}