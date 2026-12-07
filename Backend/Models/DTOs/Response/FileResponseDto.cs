namespace Backend.Models.DTOs.Response;

public sealed record FileResponseDto(
    uint Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTime CreatedAtUtc,
    uint OwnerId);

public sealed record FileDownloadResult(
    Stream Stream,
    string ContentType,
    string FileName);