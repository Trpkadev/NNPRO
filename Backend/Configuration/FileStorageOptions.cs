using System.ComponentModel.DataAnnotations;

namespace Backend.Configuration;

public sealed record FileStorageOptions {
    public const string SectionName = "FileStorage";

    [Required]
    public string RootPath { get; init; } = "App_Data/uploads";

    [Range(1, long.MaxValue)]
    public long MaxFileSizeBytes { get; init; } = 104_857_600; // 100 MB

    public string[] AllowedContentTypes { get; init; } = [
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif",
        "video/mp4",
        "video/webm",
        "application/pdf",
        "text/plain",
        "application/zip"
    ];
}