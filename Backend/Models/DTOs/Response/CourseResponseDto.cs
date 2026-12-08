namespace Backend.Models.DTOs.Response;

public sealed record CourseInstructorResponseDto(
    uint Id,
    string Username,
    string Email);

// Pro seznamy kurzů: GET /api/courses, GET /api/courses/manageable
public record CourseResponseDto(
    uint Id,
    string Title,
    string Description,
    bool HasAccess,
    CourseInstructorResponseDto[] Instructors,
    int EnrolledStudentsCount,
    int SectionsCount,
    int LessonsCount);

// Nové DTO pro detail kurzu: GET /api/courses/{id}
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

// Rozšířené karty pro katalog: GET /api/courses/thumbnails
public record CourseThumbnailResponseDto(
    uint Id,
    string Title,
    string ShortDescription,
    bool HasAccess,
    bool IsEnrolled,
    CourseInstructorResponseDto[] Instructors,
    uint TotalLessons,
    uint CompletedLessons,
    decimal ProgressPercent);