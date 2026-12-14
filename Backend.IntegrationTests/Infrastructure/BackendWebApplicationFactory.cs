using Backend.Services.Collaborators;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Backend.IntegrationTests.Infrastructure;

public sealed class BackendWebApplicationFactory(IntegrationTestFixture fixture) : WebApplicationFactory<Program> {
    public const string TestJwtSecretKey = "SuperSecretTestSigningKey_AtLeast32BytesLong_2026!";
    public const string TestJwtIssuer = "NNPRO.Test.Issuer";
    public const string TestJwtAudience = "NNPRO.Test.Audience";
    public const string AllowedOrigin = "https://frontend.test.local";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        Dictionary<string, string?> settings = new() {
            ["ConnectionStrings:DefaultConnection"] = fixture.MariaDbConnectionString,
            ["ConnectionStrings:Redis"] = fixture.RedisConnectionString,
            ["DataProtection:KeyDirectory"] = fixture.DataProtectionKeyDirectory,
            ["DataProtection:CertificatePath"] = fixture.DataProtectionCertPath,
            ["DataProtection:CertificatePasswordFile"] = fixture.DataProtectionPasswordPath,
            ["JwtOptions:SecretKey"] = TestJwtSecretKey,
            ["JwtOptions:Issuer"] = TestJwtIssuer,
            ["JwtOptions:Audience"] = TestJwtAudience,
            ["JwtOptions:AccessTokenExpirationMinutes"] = "10",
            ["JwtOptions:RefreshTokenExpirationDays"] = "1",
            ["JwtOptions:MaxActiveSessionsPerUser"] = "10",
            ["JwtOptions:ConcurrentRotationGraceSeconds"] = "5",

            ["CorsSettings:AllowedOrigins:0"] = AllowedOrigin,

            ["FileStorageOptions:RootPath"] = fixture.FileStorageRootPath,
            ["FileStorageOptions:MaxFileSizeBytes"] = "10485760",
            ["FileStorageOptions:MultipartOverheadBytes"] = "1048576",
            ["FileStorageOptions:DeletedFileRetentionSeconds"] = "3600",
            ["FileStorageOptions:FileCleanupBatchSize"] = "20",
            ["FileStorageOptions:MaxUserStorageBytes"] = (128L * 1024 * 1024).ToString(),
            ["FileStorageOptions:MaxTotalStorageBytes"] = (1L * 1024 * 1024 * 1024).ToString(),

            ["DatabaseLimitsOptions:MaxItemsLoadedWithoutPagination"] = "50",

            ["BackgroundJobsOptions:NetworkDelayToleranceSeconds"] = "5",
            ["BackgroundJobsOptions:QuizAttemptCleanupIntervalSeconds"] = "30",
            ["BackgroundJobsOptions:FileCleanupIntervalSeconds"] = "3600",
            ["BackgroundJobsOptions:QuizAttemptCleanupBatchSize"] = "500",
            ["BackgroundJobsOptions:RefreshTokenCleanupIntervalSeconds"] = "86400",

            ["LoggingFileOptions:LogDirectory"] = fixture.LogDirectory,
            ["LoggingFileOptions:LogRetentionDays"] = "14",
            ["LoggingFileOptions:MaxDailySegments"] = "10",
            ["LoggingFileOptions:StandardDailyLimitBytes"] = (45L * 1024 * 1024).ToString(),
            ["LoggingFileOptions:MaxDailyFileSizeBytes"] = (50L * 1024 * 1024).ToString(),

            ["ApiLimitsOptions:MaxJsonRequestBodyBytes"] = (2L * 1024 * 1024).ToString(),
            ["ApiLimitsOptions:MaxFilterCount"] = "10",
            ["ApiLimitsOptions:MaxFilterKeyLength"] = "64",
            ["ApiLimitsOptions:MaxFilterValueLength"] = "128",

            ["RateLimitingOptions:PublicAnonymousReadPerMinute"] = "20",
            ["RateLimitingOptions:PublicAnonymousWritePerMinute"] = "5",
            ["RateLimitingOptions:PublicAuthenticatedReadPerMinute"] = "100",
            ["RateLimitingOptions:PublicAuthenticatedWritePerMinute"] = "30",
            ["RateLimitingOptions:AuthRequestsPerMinute"] = "10",
            ["RateLimitingOptions:EnrollmentRequestsPerMinute"] = "5",

            ["PasswordHashingOptions:MemorySizeKiB"] = "8192",
            ["PasswordHashingOptions:Iterations"] = "1",
            ["PasswordHashingOptions:Parallelism"] = "1",
            ["PasswordHashingOptions:MaxConcurrentHashes"] = "4",

            ["RedisOptions:InstancePrefix"] = "Elearning_Test_"
        };

        foreach ((string key, string? value) in settings)
            builder.UseSetting(key, value);

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));

        builder.ConfigureTestServices(services => {
            List<ServiceDescriptor> hosted = [
                .. services.Where(d => d.ServiceType == typeof(IHostedService)
                                       && (d.ImplementationType == typeof(ExpiredQuizAttemptCleanupService)
                                           || d.ImplementationType == typeof(FileCleanupService)
                                           || d.ImplementationType == typeof(ExpiredRefreshTokenCleanupService)))
            ];

            foreach (var descriptor in hosted)
                services.Remove(descriptor);
        });
    }
}