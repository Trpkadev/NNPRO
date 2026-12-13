namespace Backend.Models.DTOs.Response;

public sealed record AdminSessionResponseDto {
    public required Guid SessionId { get; init; }
    public required string? DeviceName { get; init; }
    public required string? UserAgent { get; init; }
    public required string? CreatedByIp { get; init; }
    public required DateTime CreatedAtUtc { get; init; }
    public required DateTime ExpiresAtUtc { get; init; }
}