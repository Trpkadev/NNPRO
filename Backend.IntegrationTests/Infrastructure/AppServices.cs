using Backend.Configuration;
using Backend.Data;
using Backend.Extensions;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Backend.IntegrationTests.Infrastructure;

public sealed class AppServices {
    private readonly IntegrationTestFixture _fixture;
    private readonly AppDbContext _db;
    private readonly TimeProvider _time;
    private readonly FixedCurrentUser _currentUser;
    private readonly IConnectionMultiplexer _redis;

    public AppServices(IntegrationTestFixture fixture, AppDbContext db, uint currentUserId, TimeProvider? time = null)
    {
        _fixture = fixture;
        _db = db;
        _time = time ?? TimeProvider.System;
        _currentUser = new FixedCurrentUser(currentUserId);
        _redis = ConnectionMultiplexer.Connect(fixture.RedisConnectionString);
    }

    public FixedCurrentUser CurrentUser => _currentUser;

    private IOptions<JwtOptions> Jwt => Options.Create(new JwtOptions {
        SecretKey = BackendWebApplicationFactory.TestJwtSecretKey,
        Issuer = BackendWebApplicationFactory.TestJwtIssuer,
        Audience = BackendWebApplicationFactory.TestJwtAudience,
        AccessTokenExpirationMinutes = 10,
        RefreshTokenExpirationDays = 1
    });

    private IOptions<Config> Config => Options.Create(new Config());

    private IPaginationPolicy Pagination => new PaginationPolicy(
        Options.Create(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 50 }));

    private IHasher Hasher => new Argon2Hasher();
    private IRefreshTokenHasher RefreshHasher => new RefreshTokenHasher();
    private IQuizShuffler Shuffler => new QuizShuffler(Jwt);
    private ILoginThrottleService LoginThrottle => new LoginThrottleService(_redis);

    private ITokenBlacklistService TokenBlacklist => new TokenBlacklistService(
        new RedisCache(Options.Create(new RedisCacheOptions {
            Configuration = _fixture.RedisConnectionString,
            InstanceName = "Elearning_"
        })),
        NullLogger<TokenBlacklistService>.Instance);

    private JwtTokenGenerator JwtGenerator => new(Jwt, NullLogger<JwtTokenGenerator>.Instance, _time);

    private CourseAuthorization Authz => new(_db, _currentUser, NullLogger<CourseAuthorization>.Instance);

    private RefreshTokenService RefreshTokens => new(
        _db,
        NullLogger<RefreshTokenService>.Instance,
        Jwt,
        _time,
        TokenBlacklist,
        JwtGenerator,
        RefreshHasher);

    public AuthService Auth => new(
        _db,
        Hasher,
        _time,
        RefreshTokens,
        LoginThrottle,
        NullLogger<AuthService>.Instance);

    public CourseService Courses => new(
        _db,
        _currentUser,
        Pagination,
        Hasher,
        NullLogger<CourseService>.Instance,
        Authz);

    public EnrollmentService Enrollments => new(
        _db,
        _currentUser,
        Pagination,
        Hasher,
        NullLogger<EnrollmentService>.Instance,
        _time,
        Authz);

    public LessonService Lessons => new(
        _db,
        _currentUser,
        Pagination,
        NullLogger<LessonService>.Instance,
        _time,
        Authz);

    public QuizAttemptService QuizAttempts => new(
        _db,
        _currentUser,
        Pagination,
        Config,
        NullLogger<QuizAttemptService>.Instance,
        _time,
        new AttemptConcurrencyGate(_fixture.CreateDbContextFactory(_time)),
        Authz,
        Shuffler);
}
