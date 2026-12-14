using System.ComponentModel.DataAnnotations;
using Backend.Configuration;

namespace Backend.Tests;

public class OptionsValidationTests {
    private static List<ValidationResult> Validate(object instance)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, true);
        return results;
    }

    [Fact]
    public void JwtOptions_key_length_and_ranges()
    {
        var valid = new JwtOptions {
            SecretKey = new string('a',
                32),
            Issuer = "issuer",
            Audience = "audience",
            AccessTokenExpirationMinutes = 10,
            RefreshTokenExpirationDays = 1,
            MaxActiveSessionsPerUser = 5,
            ConcurrentRotationGraceSeconds = 15
        };
        Assert.Empty(Validate(valid));

        Assert.Empty(Validate(valid with { SecretKey = new string('ě', 16) }));

        Assert.Contains(Validate(valid with { SecretKey = new string('a', 31) }), r => r.ErrorMessage == Resources.ErrorJwtSigningKeyTooShort);

        Assert.Equal(2, Validate(valid with {
            AccessTokenExpirationMinutes = 0,
            RefreshTokenExpirationDays = 0
        }).Count);
    }

    [Fact]
    public void Config_FileStorage_DatabaseLimits_ranges()
    {
        Assert.Equal(5, Validate(new BackgroundJobsOptions {
            NetworkDelayToleranceSeconds = 121,
            QuizAttemptCleanupIntervalSeconds = 0,
            FileCleanupIntervalSeconds = 10,
            QuizAttemptCleanupBatchSize = 0,
            RefreshTokenCleanupIntervalSeconds = 0
        }).Count);

        Assert.Equal(6, Validate(new FileStorageOptions {
            RootPath = "",
            MaxFileSizeBytes = 0,
            DeletedFileRetentionSeconds = 10,
            FileCleanupBatchSize = 0,
            MultipartOverheadBytes = 0,
            MaxUserStorageBytes = 0,
            MaxTotalStorageBytes = 0
        }).Count);

        Assert.NotEmpty(Validate(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 0 }));
    }

    [Fact]
    public void Cross_property_limits_and_cors_validation()
    {
        Assert.Empty(Validate(new CorsSettings()));

        Assert.NotEmpty(Validate(new FileStorageOptions {
            RootPath = "uploads",
            MaxFileSizeBytes = 200,
            MultipartOverheadBytes = 10,
            DeletedFileRetentionSeconds = 600,
            FileCleanupBatchSize = 10,
            MaxUserStorageBytes = 100,
            MaxTotalStorageBytes = 50
        }));

        Assert.NotEmpty(Validate(new LoggingFileOptions {
            LogDirectory = "logs",
            LogRetentionDays = 14,
            MaxDailySegments = 10,
            StandardDailyLimitBytes = 50 * 1024 * 1024,
            MaxDailyFileSizeBytes = 45 * 1024 * 1024
        }));
    }
}