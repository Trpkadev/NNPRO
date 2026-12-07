namespace Backend.Models.DTOs.Response;

public sealed record LessonResponseDto(
    uint Id,
    string Title,
    string Content,
    uint? VideoId,
    uint[] AttachmentIds,
    ushort Order,
    uint SectionId);

public sealed record LessonResponseWrapperDto(
    LessonResponseDto[] LessonResponseDto,
    uint TotalLessons,
    uint CompletedLessons);

public sealed record AttachmentResponseDto(
    uint Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    uint LessonId);