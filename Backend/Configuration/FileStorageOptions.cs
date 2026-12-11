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

    [Range(1, long.MaxValue)]
    public long MaxUserStorageBytes { get; init; } = 256L * 1024 * 1024; // 256 MiB per user

    [Range(1, long.MaxValue)]
    public long MaxTotalStorageBytes { get; init; } = 1L * 1024 * 1024 * 1024; // 10 GiB total
}