using System.ComponentModel.DataAnnotations;

namespace Backend.Models.DTOs.Request;

public sealed record CreateLessonRequestDto(
    [Required] [MaxLength(128)] string Title,
    [Required] [MaxLength(16_384)] string Content,
    [Range(1, uint.MaxValue)] uint? VideoId,
    [Range(0, ushort.MaxValue)] ushort Order,
    [Range(1, uint.MaxValue)] uint SectionId);

public sealed record AttachmentRequestDto(
    [Range(1, uint.MaxValue)] uint LessonId,
    [Range(1, uint.MaxValue)] uint FileId);

public sealed record UpdateProgressDto(
    bool IsCompleted);