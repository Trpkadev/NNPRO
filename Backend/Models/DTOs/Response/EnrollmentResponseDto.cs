using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record EnrolledStudentResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Username,
    [property: Filterable] [property: Sortable] string Email,
    [property: Filterable] [property: Sortable] DateTime EnrolledAtUtc,
    [property: Filterable] [property: Sortable] uint CompletedLessons,
    [property: Filterable] [property: Sortable] uint TotalLessons,
    [property: Filterable] [property: Sortable] decimal ProgressPercent);