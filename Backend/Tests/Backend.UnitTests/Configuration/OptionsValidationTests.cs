using System.ComponentModel.DataAnnotations;
using Backend.Configuration;

namespace Backend.UnitTests.Configuration;

public sealed class OptionsValidationTests {
    private static List<ValidationResult> Validate(object instance)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void JwtOptions_ValidatesKeyLengthInUtf8BytesAndRanges()
    {
        var valid = new JwtOptions {
            SecretKey = new string('a', 32),
            Issuer = "issuer",
            Audience = "audience",
            AccessTokenExpirationMinutes = 10,
            RefreshTokenExpirationDays = 1
        };
        Validate(valid).ShouldBeEmpty();

        // 16 two-byte UTF-8 characters == 32 bytes -> valid
        var validMultiByte = valid with { SecretKey = new string('ě', 16) };
        Validate(validMultiByte).ShouldBeEmpty();

        // 31 ASCII bytes -> invalid
        var tooShort = valid with { SecretKey = new string('a', 31) };
        Validate(tooShort).ShouldContain(r => r.ErrorMessage == Resources.ErrorJwtSigningKeyTooShort);

        var badExpiration = valid with { AccessTokenExpirationMinutes = 0, RefreshTokenExpirationDays = 0 };
        Validate(badExpiration).Count.ShouldBe(2);
    }

    [Fact]
    public void Config_FileStorage_And_DatabaseLimits_ValidateRanges()
    {
        Validate(new Config()).ShouldBeEmpty();
        Validate(new Config { NetworkDelayToleranceSeconds = 121, QuizAttemptCleanupIntervalSeconds = 0, FileCleanupIntervalSeconds = 10, QuizAttemptCleanupBatchSize = 0 })
            .Count.ShouldBe(4);

        Validate(new FileStorageOptions()).ShouldBeEmpty();
        Validate(new FileStorageOptions { RootPath = "", MaxFileSizeBytes = 0, DeletedFileRetentionSeconds = 10, FileCleanupBatchSize = 0 })
            .Count.ShouldBe(4);

        Validate(new DatabaseLimitsOptions()).ShouldBeEmpty();
        Validate(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 0 }).ShouldNotBeEmpty();
    }
}
