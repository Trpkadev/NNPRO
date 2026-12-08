using System.ComponentModel.DataAnnotations;

namespace Backend.Configuration;

public sealed record Config {
    [Range(0, 120)]
    public ushort NetworkDelayToleranceSeconds { get; init; } = 5;

    [Range(1, 3600)]
    public int QuizAttemptCleanupIntervalSeconds { get; init; } = 30;

    [Range(600, 86400)]
    public int FileCleanupIntervalSeconds { get; init; } = 3600;

    [Range(1, 5000)]
    public int QuizAttemptCleanupBatchSize { get; init; } = 500;
}