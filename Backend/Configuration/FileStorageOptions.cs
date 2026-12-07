using System.ComponentModel.DataAnnotations;

namespace Backend.Configuration;

public sealed record FileStorageOptions {
    [Required]
    public required string RootPath { get; init; }

    [Range(1, long.MaxValue)]
    public long MaxFileSizeBytes { get; init; }

    public required string[] AllowedContentTypes { get; init; }
}