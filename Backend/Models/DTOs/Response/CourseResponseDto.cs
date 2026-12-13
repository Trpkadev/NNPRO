using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record CourseInstructorResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Username,
    [property: Filterable] [property: Sortable] string Email);

public record CourseResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Title,
    string Description,
    bool HasAccess,
    CourseInstructorResponseDto[] Instructors,
    [property: Filterable] [property: Sortable] int EnrolledStudentsCount,
    [property: Filterable] [property: Sortable] int SectionsCount,
    [property: Filterable] [property: Sortable] int LessonsCount);

public sealed record CourseDetailResponseDto(
    uint Id,
    string Title,
    string Description,
    bool HasAccess,
    CourseInstructorResponseDto[] Instructors,
    SectionDetailResponseDto[] Sections,
    uint CompletedLessons,
    uint TotalLessons,
    decimal ProgressPercent);

public record CourseThumbnailResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Title,
    string ShortDescription,
    bool HasAccess,
    bool IsEnrolled,
    CourseInstructorResponseDto[] Instructors,
    [property: Filterable] [property: Sortable] uint TotalLessons,
    [property: Filterable] [property: Sortable] uint CompletedLessons,
    [property: Filterable] [property: Sortable] decimal ProgressPercent,
    bool NeedsAccessKey);