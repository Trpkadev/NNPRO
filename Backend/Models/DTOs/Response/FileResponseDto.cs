using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record FileResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string FileName,
    [property: Filterable] [property: Sortable] string ContentType,
    [property: Filterable] [property: Sortable] long SizeBytes,
    [property: Filterable] [property: Sortable] DateTime CreatedAtUtc,
    [property: Filterable] [property: Sortable] uint OwnerId);

public sealed record FileDownloadResult(
    Stream Stream,
    string ContentType,
    string FileName);