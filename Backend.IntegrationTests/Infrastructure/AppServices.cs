using Backend.Configuration;
using Backend.Data;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Backend.IntegrationTests.Infrastructure;

public sealed class AppServices(IntegrationTestFixture fixture, AppDbContext db, uint currentUserId, TimeProvider? time = null) {

    private static readonly IOptions<JwtOptions> JwtOptions = Options.Create(new JwtOptions {
        SecretKey = BackendWebApplicationFactory.TestJwtSecretKey,
        Issuer = BackendWebApplicationFactory.TestJwtIssuer,
        Audience = BackendWebApplicationFactory.TestJwtAudience,
        AccessTokenExpirationMinutes = 10,
        RefreshTokenExpirationDays = 1,
        MaxActiveSessionsPerUser = 10,
        ConcurrentRotationGraceSeconds = 5
    });

    private static readonly IOptions<BackgroundJobsOptions> BackgroundJobOptions = Options.Create(new BackgroundJobsOptions {
        NetworkDelayToleranceSeconds = 5,
        QuizAttemptCleanupIntervalSeconds = 30,
        FileCleanupIntervalSeconds = 3600,
        QuizAttemptCleanupBatchSize = 500,
        RefreshTokenCleanupIntervalSeconds = 86400
    });

    private static readonly IOptions<RedisOptions> RedisOptions = Options.Create(new RedisOptions {
        InstancePrefix = "Elearning_"
    });

    private static readonly IOptions<PasswordHashingOptions> PasswordHashingOptions = Options.Create(new PasswordHashingOptions {
        MemorySizeKiB = Argon2Hasher.MinMemoryKiB,
        Iterations = 1,
        Parallelism = 1,
        MaxConcurrentHashes = 4
    });

    private static readonly IPaginationPolicy Pagination = new PaginationPolicy(Options.Create(new DatabaseLimitsOptions {
        MaxItemsLoadedWithoutPagination = 50
    }));

    private static readonly IHasher Hasher = new Argon2Hasher(PasswordHashingOptions);
    private static readonly IRefreshTokenHasher RefreshHasher = new RefreshTokenHasher();
    private static readonly IQuizShuffler Shuffler = new QuizShuffler(JwtOptions);
    private readonly IConnectionMultiplexer _redis = ConnectionMultiplexer.Connect(fixture.RedisConnectionString);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private FixedCurrentUser CurrentUser { get; } = new(currentUserId);

    private ILoginThrottleService LoginThrottle => new LoginThrottleService(_redis, RedisOptions);

    private ITokenBlacklistService TokenBlacklist => new TokenBlacklistService(
        new RedisCache(Options.Create(new RedisCacheOptions {
            Configuration = fixture.RedisConnectionString,
            InstanceName = RedisOptions.Value.InstancePrefix
        })),
        NullLogger<TokenBlacklistService>.Instance);

    private JwtTokenGenerator JwtGenerator => new(JwtOptions, NullLogger<JwtTokenGenerator>.Instance, _time);

    private CourseAuthorization Authz => new(db, CurrentUser, NullLogger<CourseAuthorization>.Instance);

    private RefreshTokenService RefreshTokens => new(
        db,
        NullLogger<RefreshTokenService>.Instance,
        JwtOptions,
        _time,
        TokenBlacklist,
        JwtGenerator,
        RefreshHasher);

    public AuthService Auth => new(
        db,
        Hasher,
        _time,
        RefreshTokens,
        LoginThrottle,
        JwtOptions,
        NullLogger<AuthService>.Instance);

    public CourseService Courses => new(
        db,
        CurrentUser,
        Pagination,
        Hasher,
        NullLogger<CourseService>.Instance,
        Authz);

    public EnrollmentService Enrollments => new(
        db,
        CurrentUser,
        Pagination,
        Hasher,
        NullLogger<EnrollmentService>.Instance,
        _time,
        Authz);

    public LessonService Lessons => new(
        db,
        CurrentUser,
        Pagination,
        NullLogger<LessonService>.Instance,
        _time,
        Authz);

    public QuizAttemptService QuizAttempts => new(
        db,
        CurrentUser,
        Pagination,
        BackgroundJobOptions,
        NullLogger<QuizAttemptService>.Instance,
        _time,
        new AttemptConcurrencyGate(fixture.CreateDbContextFactory(_time)),
        Authz,
        Shuffler);
}