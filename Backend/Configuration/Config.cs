using System.ComponentModel.DataAnnotations;
using System.Text;
using Backend.Services.Collaborators;

namespace Backend.Configuration;

public sealed record BackgroundJobsOptions {
    [Required] [Range(0, 120)]
    public required ushort NetworkDelayToleranceSeconds { get; init; }

    [Required] [Range(1, 3600)]
    public required int QuizAttemptCleanupIntervalSeconds { get; init; }

    [Required] [Range(600, 86400)]
    public required int FileCleanupIntervalSeconds { get; init; }

    [Required] [Range(60, 604800)]
    public required int RefreshTokenCleanupIntervalSeconds { get; init; }

    [Required] [Range(1, 5000)]
    public required int QuizAttemptCleanupBatchSize { get; init; }
}

public sealed record CorsSettings {
    public string[] AllowedOrigins { get; init; } = [];
}

public sealed record DatabaseLimitsOptions {
    [Required] [Range(1, int.MaxValue)]
    public required int MaxItemsLoadedWithoutPagination { get; init; }
}

public sealed record FileStorageOptions : IValidatableObject {
    [Required]
    public required string RootPath { get; init; }

    [Required] [Range(1, long.MaxValue)]
    public required long MaxFileSizeBytes { get; init; }

    [Required] [Range(0, long.MaxValue)]
    public required long MultipartOverheadBytes { get; init; }

    [Required] [Range(600, uint.MaxValue)]
    public required uint DeletedFileRetentionSeconds { get; init; }

    [Required] [Range(1, ushort.MaxValue)]
    public required ushort FileCleanupBatchSize { get; init; }

    [Required] [Range(1, long.MaxValue)]
    public required long MaxUserStorageBytes { get; init; }

    [Required] [Range(1, long.MaxValue)]
    public required long MaxTotalStorageBytes { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MaxFileSizeBytes > MaxUserStorageBytes)
            yield return new ValidationResult("MaxFileSizeBytes must not exceed MaxUserStorageBytes.", [nameof(MaxFileSizeBytes), nameof(MaxUserStorageBytes)]);

        if (MaxUserStorageBytes > MaxTotalStorageBytes)
            yield return new ValidationResult("MaxUserStorageBytes must not exceed MaxTotalStorageBytes.", [nameof(MaxUserStorageBytes), nameof(MaxTotalStorageBytes)]);
    }
}

public sealed record ApiLimitsOptions {
    [Required] [Range(1024, long.MaxValue)]
    public required long MaxJsonRequestBodyBytes { get; init; }

    [Required] [Range(1, 100)]
    public required int MaxFilterCount { get; init; }

    [Required] [Range(1, 256)]
    public required int MaxFilterKeyLength { get; init; }

    [Required] [Range(1, 2048)]
    public required int MaxFilterValueLength { get; init; }
}

public sealed record LoggingFileOptions : IValidatableObject {
    [Required]
    public required string LogDirectory { get; init; }

    [Required] [Range(1, 3650)]
    public required int LogRetentionDays { get; init; }

    [Required] [Range(1, 100)]
    public required int MaxDailySegments { get; init; }

    [Required] [Range(1024, long.MaxValue)]
    public required long StandardDailyLimitBytes { get; init; }

    [Required] [Range(1024, long.MaxValue)]
    public required long MaxDailyFileSizeBytes { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StandardDailyLimitBytes > MaxDailyFileSizeBytes)
            yield return new ValidationResult("StandardDailyLimitBytes must not exceed MaxDailyFileSizeBytes.", [nameof(StandardDailyLimitBytes), nameof(MaxDailyFileSizeBytes)]);
    }
}

public sealed record RateLimitingOptions {
    [Required] [Range(1, 10000)]
    public required int PublicAnonymousReadPerMinute { get; init; }

    [Required] [Range(1, 10000)]
    public required int PublicAnonymousWritePerMinute { get; init; }

    [Required] [Range(1, 10000)]
    public required int PublicAuthenticatedReadPerMinute { get; init; }

    [Required] [Range(1, 10000)]
    public required int PublicAuthenticatedWritePerMinute { get; init; }

    [Required] [Range(1, 1000)]
    public required int AuthRequestsPerMinute { get; init; }

    [Required] [Range(1, 1000)]
    public required int EnrollmentRequestsPerMinute { get; init; }
}

public sealed record JwtOptions : IValidatableObject {
    [Required]
    public required string SecretKey { get; init; }

    [Required]
    public required string Issuer { get; init; }

    [Required]
    public required string Audience { get; init; }

    [Range(1, 60)]
    public required int AccessTokenExpirationMinutes { get; init; }

    [Range(1, 30)]
    public required int RefreshTokenExpirationDays { get; init; }

    [Range(1, 100)]
    public required int MaxActiveSessionsPerUser { get; init; }

    [Range(1, 60)]
    public required int ConcurrentRotationGraceSeconds { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(SecretKey) && Encoding.UTF8.GetByteCount(SecretKey) < 32)
            yield return new ValidationResult(Resources.ErrorJwtSigningKeyTooShort, [nameof(SecretKey)]);
    }
}

public sealed record PasswordHashingOptions {
    [Required] [Range(Argon2Hasher.MinMemoryKiB, Argon2Hasher.MaxMemoryKiB)]
    public required int MemorySizeKiB { get; init; }

    [Required] [Range(Argon2Hasher.MinIterations, Argon2Hasher.MaxIterations)]
    public required int Iterations { get; init; }

    [Required] [Range(Argon2Hasher.MinDegreeOfParallelism, Argon2Hasher.MaxDegreeOfParallelism)]
    public required int Parallelism { get; init; }

    [Required] [Range(1, 64)]
    public required int MaxConcurrentHashes { get; init; }
}

public sealed record RedisOptions {
    [Required(AllowEmptyStrings = false)]
    public required string InstancePrefix { get; init; }
}