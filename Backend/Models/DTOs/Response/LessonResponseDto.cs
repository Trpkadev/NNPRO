using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record LessonSummaryResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Title { get; init; }
    [Filterable] [Sortable] public required ushort Order { get; init; }
    [Filterable] [Sortable] public required uint SectionId { get; init; }
    [Filterable] [Sortable] public required bool HasVideo { get; init; }
    [Filterable] [Sortable] public required int AttachmentsCount { get; init; }
    [Filterable] [Sortable] public required bool IsCompleted { get; init; }
    [Filterable] [Sortable] public required DateTime? CompletedAtUtc { get; init; }
}

public sealed record LessonNeighborDto {
    public required uint Id { get; init; }
    public required string Title { get; init; }
    public required uint SectionId { get; init; }
}

public sealed record LessonResponseDto {
    public required uint Id { get; init; }
    public required string Title { get; init; }
    public required string Content { get; init; }
    public required uint? VideoId { get; init; }
    public required ushort Order { get; init; }
    public required uint SectionId { get; init; }
    public required string SectionTitle { get; init; }
    public required uint CourseId { get; init; }
    public required string CourseTitle { get; init; }
    public required bool IsCompleted { get; init; }
    public required DateTime? CompletedAtUtc { get; init; }
    public required AttachmentResponseDto[] Attachments { get; init; }
    public required LessonNeighborDto? PreviousLesson { get; init; }
    public required LessonNeighborDto? NextLesson { get; init; }
}

public sealed record LessonResponseWrapperDto {
    public required LessonSummaryResponseDto[] Lessons { get; init; }
    public required uint TotalLessons { get; init; }
    public required uint CompletedLessons { get; init; }
}

public sealed record AttachmentResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string FileName { get; init; }
    [Filterable] [Sortable] public required string ContentType { get; init; }
    [Filterable] [Sortable] public required long SizeBytes { get; init; }
    [Filterable] [Sortable] public required uint LessonId { get; init; }
}