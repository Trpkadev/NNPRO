using System.ComponentModel.DataAnnotations;

namespace Backend.Configuration;

public sealed record FileStorageOptions {
    [Required]
    public string RootPath { get; init; } = "uploads";

    [Range(1, long.MaxValue)]
    public long MaxFileSizeBytes { get; init; } = 104857600;

    [Range(600, uint.MaxValue)]
    public uint DeletedFileRetentionSeconds { get; init; } = 3600;

    [Range(1, ushort.MaxValue)]
    public ushort FileCleanupBatchSize { get; init; } = 20;
}