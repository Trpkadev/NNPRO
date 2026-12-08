namespace Backend.Models.DTOs.Response;

// Odlehčená lekce do seznamu bez HTML Content: GET /api/sections/{sectionId}/lessons a osnova kurzu
public sealed record LessonSummaryResponseDto(
    uint Id,
    string Title,
    ushort Order,
    uint SectionId,
    bool HasVideo,
    int AttachmentsCount,
    bool IsCompleted,
    DateTime? CompletedAtUtc);

public sealed record LessonNeighborDto(
    uint Id,
    string Title,
    uint SectionId);

// Kompletní detail lekce: GET /api/lessons/{id}
public sealed record LessonResponseDto(
    uint Id,
    string Title,
    string Content,
    uint? VideoId,
    ushort Order,
    uint SectionId,
    string SectionTitle,
    uint CourseId,
    string CourseTitle,
    bool IsCompleted,
    DateTime? CompletedAtUtc,
    AttachmentResponseDto[] Attachments,
    LessonNeighborDto? PreviousLesson,
    LessonNeighborDto? NextLesson);

public sealed record LessonResponseWrapperDto(
    LessonSummaryResponseDto[] Lessons,
    uint TotalLessons,
    uint CompletedLessons);

public sealed record AttachmentResponseDto(
    uint Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    uint LessonId);