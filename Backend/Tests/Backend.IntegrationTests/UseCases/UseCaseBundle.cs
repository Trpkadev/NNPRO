using Backend.Configuration;
using Backend.Data;
using Backend.IntegrationTests.Infrastructure;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Backend.IntegrationTests.UseCases;

public sealed class UseCaseBundle(
    IntegrationTestFixture fixture,
    AppDbContext db,
    uint currentUserId = 0,
    TimeProvider? timeProvider = null,
    long? maxFileSizeBytes = null,
    int maxUnpagedItems = 50) {
    public FixedCurrentUser CurrentUser { get; } = new(currentUserId);
    public TimeProvider Time { get; } = timeProvider ?? TimeProvider.System;
    public IAuthHttpContext AuthHttpContext { get; } = Substitute.For<IAuthHttpContext>();

    public IOptions<JwtOptions> JwtOptions { get; } = Options.Create(new JwtOptions {
        SecretKey = BackendWebApplicationFactory.TestJwtSecretKey,
        Issuer = BackendWebApplicationFactory.TestJwtIssuer,
        Audience = BackendWebApplicationFactory.TestJwtAudience,
        AccessTokenExpirationMinutes = 10,
        RefreshTokenExpirationDays = 1
    });

    public IOptions<Config> AppConfig { get; } = Options.Create(new Config {
        NetworkDelayToleranceSeconds = 5,
        QuizAttemptCleanupIntervalSeconds = 30,
        FileCleanupIntervalSeconds = 3600,
        QuizAttemptCleanupBatchSize = 500
    });

    public IOptions<FileStorageOptions> StorageOptions { get; } = Options.Create(new FileStorageOptions {
        RootPath = fixture.FileStorageRootPath,
        MaxFileSizeBytes = maxFileSizeBytes ?? 10 * 1024 * 1024,
        DeletedFileRetentionSeconds = 3600,
        FileCleanupBatchSize = 20
    });

    public IPaginationPolicy PaginationPolicy { get; } = new PaginationPolicy(
        Options.Create(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = maxUnpagedItems }));

    public IPasswordHasher PasswordHasher { get; } = new Argon2PasswordHasher();
    public IRefreshTokenHasher RefreshTokenHasher { get; } = new RefreshTokenHasher();
    public IQuizShuffler QuizShuffler { get; } = new QuizShuffler();

    public TokenBlacklistService TokenBlacklist { get; } = new(
        new RedisCache(Options.Create(new RedisCacheOptions {
            Configuration = fixture.RedisConnectionString,
            InstanceName = "Elearning_"
        })),
        NullLogger<TokenBlacklistService>.Instance);

    public JwtTokenGenerator JwtGenerator => new(JwtOptions, NullLogger<JwtTokenGenerator>.Instance, Time);

    public CourseAuthorization CourseAuthorization => new(db, CurrentUser, NullLogger<CourseAuthorization>.Instance);

    public AttemptConcurrencyGate ConcurrencyGate => new(fixture.CreateDbContextFactory(Time));

    public RefreshTokenService RefreshTokenService => new(
        db, NullLogger<RefreshTokenService>.Instance, JwtOptions, Time, TokenBlacklist, JwtGenerator, RefreshTokenHasher);

    public AuthService AuthService => new(
        db, NullLogger<AuthService>.Instance, PasswordHasher, RefreshTokenService);

    public AdminSessionService AdminSessionService => new(
        db, PaginationPolicy, JwtOptions, Time, TokenBlacklist, RefreshTokenService);

    public UserService UserService => new(
        db, CurrentUser, PaginationPolicy, NullLogger<UserService>.Instance, JwtOptions, Time, RefreshTokenService, PasswordHasher, AuthHttpContext, CourseAuthorization);

    public AdminService AdminService => new(
        db, CurrentUser, NullLogger<AdminService>.Instance, Time, UserService, AdminSessionService);

    public CourseService CourseService => new(
        db, CurrentUser, PaginationPolicy, NullLogger<CourseService>.Instance, CourseAuthorization);

    public EnrollmentService EnrollmentService => new(
        db, CurrentUser, PaginationPolicy, NullLogger<EnrollmentService>.Instance, Time, CourseAuthorization);

    public SectionService SectionService => new(
        db, CurrentUser, PaginationPolicy, NullLogger<SectionService>.Instance, CourseAuthorization);

    public LessonService LessonService => new(
        db, CurrentUser, PaginationPolicy, NullLogger<LessonService>.Instance, Time, CourseAuthorization);

    public FileService FileService => new(
        db, CurrentUser, StorageOptions, Time, NullLogger<FileService>.Instance);

    public QuizService QuizService => new(
        db, CurrentUser, PaginationPolicy, AppConfig, Time, NullLogger<QuizService>.Instance, CourseAuthorization, QuizShuffler);

    public QuestionService QuestionService => new(
        db, CurrentUser, PaginationPolicy, AppConfig, Time, NullLogger<QuestionService>.Instance, CourseAuthorization, QuizShuffler);

    public QuizAttemptService QuizAttemptService => new(
        db, CurrentUser, PaginationPolicy, AppConfig, NullLogger<QuizAttemptService>.Instance, Time, ConcurrencyGate, CourseAuthorization, QuizShuffler);
}
