using System.Data;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Backend.Data;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MariaDb;
using Testcontainers.Redis;

namespace Backend.IntegrationTests.Infrastructure;

public sealed class IntegrationTestFixture : IAsyncLifetime {
    private static readonly MariaDbServerVersion ServerVersion = new(new Version(12, 3, 0));

    private readonly MariaDbContainer _mariaDb = new MariaDbBuilder("mariadb:12.3")
        .WithDatabase("elearning_test")
        .WithUsername("testuser")
        .WithPassword("testpass")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();

    private string[] _tableNames = [];

    public string MariaDbConnectionString => _mariaDb.GetConnectionString();
    public string RedisConnectionString => _redis.GetConnectionString();

    private string TempRootDirectory { get; set; } = "";
    public string DataProtectionKeyDirectory { get; private set; } = "";
    public string DataProtectionCertPath { get; private set; } = "";
    public string DataProtectionPasswordPath { get; private set; } = "";
    public string FileStorageRootPath { get; private set; } = "";
    public string LogDirectory { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        SetupTempEnvironment();
        await Task.WhenAll(_mariaDb.StartAsync(), _redis.StartAsync());

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();

        _tableNames = [
            .. db.Model.GetEntityTypes()
                .Select(e => e.GetTableName())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Cast<string>()
        ];
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(_mariaDb.DisposeAsync().AsTask(), _redis.DisposeAsync().AsTask());

        if (!string.IsNullOrEmpty(TempRootDirectory) && Directory.Exists(TempRootDirectory))
            try
            {
                Directory.Delete(TempRootDirectory, true);
            }
            catch
            {
                // ignored
            }
    }

    private DbContextOptions<AppDbContext> CreateDbContextOptions() => new DbContextOptionsBuilder<AppDbContext>().UseMySql(MariaDbConnectionString, ServerVersion).Options;

    public AppDbContext CreateDbContext(TimeProvider? timeProvider = null) => new(CreateDbContextOptions(), timeProvider ?? TimeProvider.System);

    public IDbContextFactory<AppDbContext> CreateDbContextFactory(TimeProvider? timeProvider = null) => new TestDbContextFactory(CreateDbContextOptions(), timeProvider ?? TimeProvider.System);

    public async Task ResetStateAsync()
    {
        await ResetDatabaseAsync();
        await ResetRedisAsync();
        ResetUploadsDirectory();
    }

    public BackendWebApplicationFactory CreateWebApplicationFactory() => new(this);

    private async Task ResetDatabaseAsync()
    {
        await using var db = CreateDbContext();
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlAsync($"SET FOREIGN_KEY_CHECKS = 0;");
            foreach (string table in _tableNames)
            {
                string escaped = table.Replace("`", "``", StringComparison.Ordinal);
                string sql = string.Concat("TRUNCATE TABLE `", escaped, "`;");
                await db.Database.ExecuteSqlRawAsync(sql);
            }
        }
        finally
        {
            if (db.Database.GetDbConnection().State == ConnectionState.Open)
            {
                await db.Database.ExecuteSqlAsync($"SET FOREIGN_KEY_CHECKS = 1;");
                await db.Database.CloseConnectionAsync();
            }
        }
    }

    private async Task ResetRedisAsync()
    {
        var result = await _redis.ExecAsync(["redis-cli", "FLUSHDB"]);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Failed to flush Redis: {result.Stderr}");
    }

    private void ResetUploadsDirectory()
    {
        if (Directory.Exists(FileStorageRootPath))
        {
            foreach (string file in Directory.EnumerateFiles(FileStorageRootPath, "*", SearchOption.AllDirectories))
                File.Delete(file);
            foreach (string dir in Directory.EnumerateDirectories(FileStorageRootPath))
                Directory.Delete(dir, true);
        }
        else
            Directory.CreateDirectory(FileStorageRootPath);
    }

    private void SetupTempEnvironment()
    {
        TempRootDirectory = Path.Combine(Path.GetTempPath(), $"nnpro-int-{Guid.NewGuid():N}");
        DataProtectionKeyDirectory = Path.Combine(TempRootDirectory, "dp_keys");
        FileStorageRootPath = Path.Combine(TempRootDirectory, "uploads");
        LogDirectory = Path.Combine(TempRootDirectory, "logs");

        Directory.CreateDirectory(DataProtectionKeyDirectory);
        Directory.CreateDirectory(FileStorageRootPath);
        Directory.CreateDirectory(LogDirectory);
        Environment.SetEnvironmentVariable("LOG_DIR", LogDirectory);

        DataProtectionCertPath = Path.Combine(TempRootDirectory, "dp-test.pfx");
        DataProtectionPasswordPath = Path.Combine(TempRootDirectory, "dp-test.pwd");

        string certPassword = $"TestCert_{Guid.NewGuid():N}!";
        File.WriteAllText(DataProtectionPasswordPath, certPassword);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=NNPRO-Test-DataProtection", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        File.WriteAllBytes(DataProtectionCertPath, cert.Export(X509ContentType.Pfx, certPassword));
    }
}

public sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options, TimeProvider timeProvider) : IDbContextFactory<AppDbContext> {
    public AppDbContext CreateDbContext() => new(options, timeProvider);

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) => Task.FromResult(CreateDbContext());
}