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
    private readonly IConnectionMultiplexer _redis = ConnectionMultiplexer.Connect(fixture.RedisConnectionString);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private FixedCurrentUser CurrentUser { get; } = new(currentUserId);

    private static IOptions<JwtOptions> Jwt => Options.Create(new JwtOptions {
        SecretKey = BackendWebApplicationFactory.TestJwtSecretKey,
        Issuer = BackendWebApplicationFactory.TestJwtIssuer,
        Audience = BackendWebApplicationFactory.TestJwtAudience,
        AccessTokenExpirationMinutes = 10,
        RefreshTokenExpirationDays = 1
    });

    private static IOptions<Config> Config => Options.Create(new Config());

    private static IPaginationPolicy Pagination => new PaginationPolicy(Options.Create(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 50 }));

    private static IHasher Hasher => new Argon2Hasher();
    private static IRefreshTokenHasher RefreshHasher => new RefreshTokenHasher();
    private static IQuizShuffler Shuffler => new QuizShuffler(Jwt);
    private ILoginThrottleService LoginThrottle => new LoginThrottleService(_redis);

    private ITokenBlacklistService TokenBlacklist => new TokenBlacklistService(
        new RedisCache(Options.Create(new RedisCacheOptions {
            Configuration = fixture.RedisConnectionString,
            InstanceName = "Elearning_"
        })),
        NullLogger<TokenBlacklistService>.Instance);

    private JwtTokenGenerator JwtGenerator => new(Jwt, NullLogger<JwtTokenGenerator>.Instance, _time);

    private CourseAuthorization Authz => new(db, CurrentUser, NullLogger<CourseAuthorization>.Instance);

    private RefreshTokenService RefreshTokens => new(
        db,
        NullLogger<RefreshTokenService>.Instance,
        Jwt,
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
        Config,
        NullLogger<QuizAttemptService>.Instance,
        _time,
        new AttemptConcurrencyGate(fixture.CreateDbContextFactory(_time)),
        Authz,
        Shuffler);
}