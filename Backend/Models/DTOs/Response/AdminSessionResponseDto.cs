using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record AdminSessionResponseDto {
    [Filterable] [Sortable] public required Guid SessionId { get; init; }
    [Filterable] [Sortable] public required string? DeviceName { get; init; }
    [Filterable] [Sortable] public required string? UserAgent { get; init; }
    [Filterable] [Sortable] public required string? CreatedByIp { get; init; }
    [Filterable] [Sortable] public required DateTime CreatedAtUtc { get; init; }
    [Filterable] [Sortable] public required DateTime ExpiresAtUtc { get; init; }
}