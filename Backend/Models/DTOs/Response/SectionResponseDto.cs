namespace Backend.Models.DTOs.Response;

// Pro GET /api/sections/{sectionId}
public record SectionResponseDto(
    uint Id,
    string Title,
    ushort Order,
    uint CourseId,
    uint TotalLessons,
    uint CompletedLessons);

// Pro osnovu v CourseDetailResponseDto a GET /api/courses/{courseId}/sections
public sealed record SectionDetailResponseDto(
    uint Id,
    string Title,
    ushort Order,
    uint CourseId,
    uint TotalLessons,
    uint CompletedLessons,
    LessonSummaryResponseDto[] Lessons,
    QuizSummaryResponseDto[] Quizzes);