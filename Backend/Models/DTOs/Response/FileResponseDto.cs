using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record FileResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string FileName { get; init; }
    [Filterable] [Sortable] public required string ContentType { get; init; }
    [Filterable] [Sortable] public required long SizeBytes { get; init; }
    [Filterable] [Sortable] public required DateTime CreatedAtUtc { get; init; }
    [Filterable] [Sortable] public required uint OwnerId { get; init; }
}

public sealed record FileDownloadResult(
    Stream Stream,
    string ContentType,
    string FileName);