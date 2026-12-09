using System.Net;
using Backend.Services.Collaborators;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Backend.IntegrationTests.Infrastructure;

public sealed class BackendWebApplicationFactory(
    IntegrationTestFixture fixture,
    TimeProvider? timeProvider = null,
    bool disableBackgroundServices = true,
    string? simulatedClientIp = null,
    Dictionary<string, string?>? extraConfig = null) : WebApplicationFactory<Program> {
    public const string TestJwtSecretKey = "SuperSecretTestSigningKey_AtLeast32BytesLong_2026!";
    public const string TestJwtIssuer = "NNPRO.Test.Issuer";
    public const string TestJwtAudience = "NNPRO.Test.Audience";
    public const string AllowedOrigin = "https://frontend.test.local";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        var settings = new Dictionary<string, string?> {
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

        if (extraConfig is not null)
        {
            foreach ((string key, string? value) in extraConfig)
                settings[key] = value;
        }

        // UseSetting populates host configuration BEFORE Program.cs runs AddAppConfiguration / AddPersistence.
        foreach ((string key, string? value) in settings)
            builder.UseSetting(key, value);

        builder.ConfigureAppConfiguration((_, configBuilder) => configBuilder.AddInMemoryCollection(settings));

        builder.ConfigureTestServices(services => {
            if (timeProvider is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(timeProvider);
            }

            if (disableBackgroundServices)
            {
                var hostedDescriptors = services
                    .Where(d => d.ServiceType == typeof(IHostedService) &&
                                (d.ImplementationType == typeof(ExpiredQuizAttemptCleanupService) ||
                                 d.ImplementationType == typeof(FileCleanupService)))
                    .ToList();

                foreach (var descriptor in hostedDescriptors)
                    services.Remove(descriptor);
            }

            if (!string.IsNullOrWhiteSpace(simulatedClientIp))
            {
                services.AddSingleton<IStartupFilter>(new SimulatedRemoteIpStartupFilter(IPAddress.Parse(simulatedClientIp)));
            }
        });
    }

    private sealed class SimulatedRemoteIpStartupFilter(IPAddress remoteIp) : IStartupFilter {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app => {
            app.Use(async (context, middlewareNext) => {
                context.Connection.RemoteIpAddress ??= remoteIp;
                await middlewareNext();
            });
            next(app);
        };
    }
}
