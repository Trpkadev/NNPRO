using System.ComponentModel.DataAnnotations;
using Backend.Configuration;

namespace Backend.Tests;

public class OptionsValidationTests {
    private static List<ValidationResult> Validate(object instance)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void JwtOptions_key_length_and_ranges()
    {
        var valid = new JwtOptions {
            SecretKey = new string('a', 32),
            Issuer = "issuer",
            Audience = "audience",
            AccessTokenExpirationMinutes = 10,
            RefreshTokenExpirationDays = 1
        };
        Assert.Empty(Validate(valid));

        // 16 two-byte chars => 32 utf8 bytes
        Assert.Empty(Validate(valid with { SecretKey = new string('ě', 16) }));

        Assert.Contains(Validate(valid with { SecretKey = new string('a', 31) }),
            r => r.ErrorMessage == Resources.ErrorJwtSigningKeyTooShort);

        Assert.Equal(2, Validate(valid with {
            AccessTokenExpirationMinutes = 0,
            RefreshTokenExpirationDays = 0
        }).Count);
    }

    [Fact]
    public void Config_FileStorage_DatabaseLimits_ranges()
    {
        Assert.Empty(Validate(new Config()));
        Assert.Equal(4, Validate(new Config {
            NetworkDelayToleranceSeconds = 121,
            QuizAttemptCleanupIntervalSeconds = 0,
            FileCleanupIntervalSeconds = 10,
            QuizAttemptCleanupBatchSize = 0
        }).Count);

        Assert.Empty(Validate(new FileStorageOptions()));
        Assert.Equal(4, Validate(new FileStorageOptions {
            RootPath = "",
            MaxFileSizeBytes = 0,
            DeletedFileRetentionSeconds = 10,
            FileCleanupBatchSize = 0
        }).Count);

        Assert.Empty(Validate(new DatabaseLimitsOptions()));
        Assert.NotEmpty(Validate(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 0 }));
    }
}
