using Backend.Services.Collaborators;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
            ["CorsSettings:AllowedOrigins:0"] = AllowedOrigin,
            ["FileStorageOptions:RootPath"] = fixture.FileStorageRootPath,
            ["FileStorageOptions:MaxFileSizeBytes"] = "10485760",
            ["FileStorageOptions:DeletedFileRetentionSeconds"] = "3600",
            ["FileStorageOptions:FileCleanupBatchSize"] = "20",
            ["DatabaseLimitsOptions:MaxItemsLoadedWithoutPagination"] = "50",
            ["Config:NetworkDelayToleranceSeconds"] = "5",
            ["Config:QuizAttemptCleanupIntervalSeconds"] = "30",
            ["Config:FileCleanupIntervalSeconds"] = "3600",
            ["Config:QuizAttemptCleanupBatchSize"] = "500"
        };

        foreach ((string key, string? value) in settings)
            builder.UseSetting(key, value);

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));

        builder.ConfigureTestServices(services => {
            var hosted = services
                .Where(d => d.ServiceType == typeof(IHostedService) &&
                            (d.ImplementationType == typeof(ExpiredQuizAttemptCleanupService) ||
                             d.ImplementationType == typeof(FileCleanupService) ||
                             d.ImplementationType == typeof(ExpiredRefreshTokenCleanupService)))
                .ToList();

            foreach (var descriptor in hosted)
                services.Remove(descriptor);
        });
    }
}
