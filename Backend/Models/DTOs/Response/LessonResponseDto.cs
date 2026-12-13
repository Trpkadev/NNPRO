using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record LessonSummaryResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Title,
    [property: Filterable] [property: Sortable] ushort Order,
    [property: Filterable] [property: Sortable] uint SectionId,
    [property: Filterable] [property: Sortable] bool HasVideo,
    [property: Filterable] [property: Sortable] int AttachmentsCount,
    [property: Filterable] [property: Sortable] bool IsCompleted,
    [property: Filterable] [property: Sortable] DateTime? CompletedAtUtc);

public sealed record LessonNeighborDto(
    uint Id,
    string Title,
    uint SectionId);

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
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string FileName,
    [property: Filterable] [property: Sortable] string ContentType,
    [property: Filterable] [property: Sortable] long SizeBytes,
    [property: Filterable] [property: Sortable] uint LessonId);