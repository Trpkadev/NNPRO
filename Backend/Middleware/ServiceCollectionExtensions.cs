using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases;
using Backend.Services.UseCases.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;
using IPNetwork=System.Net.IPNetwork;

namespace Backend.Middleware;

public static class ServiceCollectionExtensions {
    extension(IServiceCollection services) {
        public IServiceCollection AddAppConfiguration(IConfiguration configuration)
        {
            services.AddValidatedOptions<FileStorageOptions>();
            services.AddValidatedOptions<DatabaseLimitsOptions>();
            services.AddValidatedOptions<BackgroundJobsOptions>();
            services.AddValidatedOptions<JwtOptions>();
            services.AddValidatedOptions<CorsSettings>();
            services.AddValidatedOptions<ApiLimitsOptions>();
            services.AddValidatedOptions<LoggingFileOptions>();
            services.AddValidatedOptions<RateLimitingOptions>();
            services.AddValidatedOptions<RedisOptions>();
            services.AddValidatedOptions<PasswordHashingOptions>();

            services.Configure<RouteOptions>(options => options.ConstraintMap.Add("uint", typeof(UintRouteConstraint)));

            services.Configure<ForwardedHeadersOptions>(options => {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = 1;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();

                options.KnownProxies.Add(IPAddress.Loopback);
                options.KnownProxies.Add(IPAddress.IPv6Loopback);

                string[] proxyIps = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
                foreach (string ip in proxyIps)
                    if (IPAddress.TryParse(ip, out var parsedIp))
                        options.KnownProxies.Add(parsedIp);

                string[] proxyCidrs = configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];
                foreach (string cidr in proxyCidrs)
                    if (IPNetwork.TryParse(cidr, out var network))
                        options.KnownIPNetworks.Add(network);

                if (proxyIps.Length != 0 || proxyCidrs.Length != 0)
                    return;

                options.KnownIPNetworks.Add(new IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
                options.KnownIPNetworks.Add(new IPNetwork(IPAddress.Parse("10.0.0.0"), 8));
                options.KnownIPNetworks.Add(new IPNetwork(IPAddress.Parse("192.168.0.0"), 16));
            });

            services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

            string dpKeyDirectory = ResolveAndEnsureDataProtectionKeyDirectory(configuration);

            string? certificatePath = configuration["DataProtection:CertificatePath"];
            string? certificatePasswordFile = configuration["DataProtection:CertificatePasswordFile"];

            if (string.IsNullOrWhiteSpace(certificatePath) || string.IsNullOrWhiteSpace(certificatePasswordFile))
                throw new InvalidOperationException("Data Protection key persistence requires a certificate path and password file.");

            certificatePath = ResolveDataProtectionPath(certificatePath);
            certificatePasswordFile = ResolveDataProtectionPath(certificatePasswordFile);

            if (!File.Exists(certificatePath))
                throw new InvalidOperationException($"The Data Protection certificate file was not found at '{certificatePath}'.");

            if (!File.Exists(certificatePasswordFile))
                throw new InvalidOperationException($"The Data Protection certificate password file was not found at '{certificatePasswordFile}'.");

            string certificatePassword = File.ReadAllText(certificatePasswordFile).TrimEnd('\r', '\n');
            if (string.IsNullOrEmpty(certificatePassword))
                throw new InvalidOperationException("The Data Protection certificate password file is empty.");

            var certificate = X509CertificateLoader.LoadPkcs12FromFile(certificatePath, certificatePassword);
            if (!certificate.HasPrivateKey)
            {
                certificate.Dispose();
                throw new InvalidOperationException("The Data Protection certificate must include its private key.");
            }

            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(dpKeyDirectory))
                .ProtectKeysWithCertificate(certificate);

            services.AddOptions<KestrelServerOptions>()
                .Configure<IOptions<ApiLimitsOptions>>((options, apiLimits) =>
                    options.Limits.MaxRequestBodySize = apiLimits.Value.MaxJsonRequestBodyBytes);

            services.AddOptions<FormOptions>()
                .Configure<IOptions<FileStorageOptions>>((form, fileOptions) =>
                    form.MultipartBodyLengthLimit = fileOptions.Value.MaxFileSizeBytes + fileOptions.Value.MultipartOverheadBytes);

            return services;
        }

        public IServiceCollection AddPersistence(IConfiguration configuration)
        {
            string connectionString = configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException(Resources.ErrorDefaultConnectionStringMissing);
            string redisConnectionString = configuration.GetConnectionString("Redis") ?? throw new InvalidOperationException(Resources.ErrorRedisConnectionStringMissing);

            var serverVersion = new MariaDbServerVersion(new Version(12, 3, 0));
            services.AddDbContextFactory<AppDbContext>(options => options.UseMySql(connectionString, serverVersion));
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));
            services.AddStackExchangeRedisCache(_ => {});
            services.AddOptions<RedisCacheOptions>()
                .Configure<IConnectionMultiplexer, IOptions<RedisOptions>>((options, multiplexer, redisOptions) => {
                    options.ConnectionMultiplexerFactory = () => Task.FromResult(multiplexer);
                    options.InstanceName = redisOptions.Value.InstancePrefix;
                });

            return services;
        }

        public IServiceCollection AddApiControllersAndErrorHandling()
        {
            services.AddControllers(options => {
                    options.Filters.Add<ApiResponseWrapperFilter>();
                    options.ModelMetadataDetailsProviders.Add(new LocalizedValidationMetadataProvider());

                    var provider = options.ModelBindingMessageProvider;
                    provider.SetAttemptedValueIsInvalidAccessor((val, field) => string.Format(Resources.ModelBindingFieldInvalidValue, val, field));
                    provider.SetMissingBindRequiredValueAccessor(field => string.Format(Resources.ModelBindingMissingValue, field));
                    provider.SetMissingKeyOrValueAccessor(() => Resources.ModelBindingMissingKeyOrValue);
                    provider.SetMissingRequestBodyRequiredValueAccessor(() => Resources.ModelBindingMissingBody);
                    provider.SetNonPropertyAttemptedValueIsInvalidAccessor(val => string.Format(Resources.ModelBindingNonPropertyInvalidValue, val));
                    provider.SetNonPropertyUnknownValueIsInvalidAccessor(() => Resources.ModelBindingNonPropertyUnknownValueInvalid);
                    provider.SetNonPropertyValueMustBeANumberAccessor(() => Resources.ModelBindingNonPropertyMustBeNumber);
                    provider.SetUnknownValueIsInvalidAccessor(field => string.Format(Resources.ModelBindingUnknownValueInvalid, field));
                    provider.SetValueIsInvalidAccessor(val => string.Format(Resources.ModelBindingInvalidValue, val));
                    provider.SetValueMustBeANumberAccessor(field => string.Format(Resources.ModelBindingMustBeNumber, field));
                    provider.SetValueMustNotBeNullAccessor(val => string.Format(Resources.ModelBindingMustNotBeNull, val));
                })
                .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
                .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context => {
                    var problemDetails = new ValidationProblemDetails(context.ModelState) {
                        Title = Resources.ErrorBadRequestTitle,
                        Detail = Resources.ErrorBadRequestDescription,
                        Status = StatusCodes.Status400BadRequest,
                        Instance = context.HttpContext.Request.Path,
                        Extensions = { ["traceId"] = context.HttpContext.TraceIdentifier }
                    };
                    return new BadRequestObjectResult(problemDetails);
                })
                .AddDataAnnotationsLocalization(options => options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(Resources)));

            services.AddResponseCompression(options => {
                options.EnableForHttps = true;
                options.Providers.Add<BrotliCompressionProvider>();
                options.Providers.Add<GzipCompressionProvider>();
            });
            services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
            services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);

            services.AddProblemDetails();
            services.AddExceptionHandler<PaginationNeededExceptionHandler>();
            services.AddExceptionHandler<InvalidFilterExceptionHandler>();
            services.AddExceptionHandler<InvalidSortExceptionHandler>();
            services.AddExceptionHandler<TooManyRequestsExceptionHandler>();
            services.AddExceptionHandler<ServiceExceptionHandler>();
            services.AddExceptionHandler<GlobalExceptionHandler>();

            return services;
        }

        public IServiceCollection AddAppCorsAndRateLimiting()
        {
            services.AddCors();
            services.AddOptions<CorsOptions>()
                .Configure<IOptions<CorsSettings>>((cors, settings) => {
                    string[] allowedOrigins = settings.Value.AllowedOrigins;
                    cors.AddPolicy("Frontend",
                        policy => {
                            if (allowedOrigins.Length > 0)
                                policy.WithOrigins(allowedOrigins)
                                    .AllowAnyHeader()
                                    .AllowAnyMethod()
                                    .AllowCredentials();
                        });
                });

            services.AddRateLimiter(options => {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = (context, _) => {
                    TimeSpan? retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value) ? value : null;
                    throw new TooManyRequestsException(Resources.TooManyRequestsMessage, retryAfter);
                };

                options.AddPolicy("PublicGetPolicy", httpContext => {
                    var redis = httpContext.RequestServices.GetRequiredService<IConnectionMultiplexer>();
                    var limits = httpContext.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
                    var redisOpts = httpContext.RequestServices.GetRequiredService<IOptions<RedisOptions>>().Value;

                    bool isRead = HttpMethods.IsGet(httpContext.Request.Method) || HttpMethods.IsHead(httpContext.Request.Method);
                    string? identity = httpContext.User.FindFirstValue("sub") ?? NormalizeClientIp(httpContext.Connection.RemoteIpAddress);

                    string partitionKey = string.IsNullOrEmpty(identity)
                        ? $"{(isRead ? "read" : "write")}:unknown"
                        : $"{(isRead ? "read" : "write")}:{identity}";

                    int limit = string.IsNullOrEmpty(identity)
                        ? isRead ? limits.PublicAnonymousReadPerMinute : limits.PublicAnonymousWritePerMinute
                        : isRead
                            ? limits.PublicAuthenticatedReadPerMinute
                            : limits.PublicAuthenticatedWritePerMinute;

                    string keyPrefix = $"{redisOpts.InstancePrefix}rl:";
                    return RateLimitPartition.Get(partitionKey, key => new RedisFixedWindowRateLimiter(redis, keyPrefix, key, limit, TimeSpan.FromMinutes(1)));
                });

                options.AddPolicy("AuthPolicy", context => {
                    var redis = context.RequestServices.GetRequiredService<IConnectionMultiplexer>();
                    var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
                    var redisOpts = context.RequestServices.GetRequiredService<IOptions<RedisOptions>>().Value;

                    string ip = NormalizeClientIp(context.Connection.RemoteIpAddress) ?? "unknown";
                    string trimmedPath = context.Request.Path.Value?.TrimEnd('/') ?? string.Empty;
                    string route = string.IsNullOrEmpty(trimmedPath) ? "auth" : trimmedPath.ToLowerInvariant();

                    string keyPrefix = $"{redisOpts.InstancePrefix}rl:";
                    return RateLimitPartition.Get(
                        $"auth:{route}:{ip}",
                        key => new RedisFixedWindowRateLimiter(redis, keyPrefix, key, limits.AuthRequestsPerMinute, TimeSpan.FromMinutes(1)));
                });

                options.AddPolicy("EnrollmentKeyPolicy", context => {
                    var redis = context.RequestServices.GetRequiredService<IConnectionMultiplexer>();
                    var limits = context.RequestServices.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
                    var redisOpts = context.RequestServices.GetRequiredService<IOptions<RedisOptions>>().Value;

                    string identity = context.User.FindFirstValue("sub")
                                      ?? NormalizeClientIp(context.Connection.RemoteIpAddress)
                                      ?? "unknown";

                    string keyPrefix = $"{redisOpts.InstancePrefix}rl:";
                    return RateLimitPartition.Get(
                        $"enroll:{identity}",
                        key => new RedisFixedWindowRateLimiter(redis, keyPrefix, key, limits.EnrollmentRequestsPerMinute, TimeSpan.FromMinutes(1)));
                });
            });

            return services;
        }

        public IServiceCollection AddJwtAuthentication()
        {
            services.AddAuthentication(options => {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            }).AddJwtBearer();

            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<JwtOptions>>((options, jwtOpts) => {
                    var jwt = jwtOpts.Value;
                    options.TokenValidationParameters = new TokenValidationParameters {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        RequireExpirationTime = true,
                        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                        NameClaimType = "name",
                        RoleClaimType = "role",
                        ValidIssuer = jwt.Issuer,
                        ValidAudience = jwt.Audience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SecretKey)),
                        ClockSkew = TimeSpan.Zero
                    };
                    options.MapInboundClaims = false;

                    options.Events = new JwtBearerEvents {
                        OnTokenValidated = async context => {
                            var blacklistService = context.HttpContext.RequestServices.GetRequiredService<ITokenBlacklistService>();
                            string? jti = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Jti);

                            if (!string.IsNullOrEmpty(jti) && await blacklistService.IsBlacklistedAsync(jti, context.HttpContext.RequestAborted))
                                context.Fail(Resources.ErrorAccessTokenRevoked);
                        }
                    };
                });

            services.AddAuthorization();

            return services;
        }

        public IServiceCollection AddApplicationServices()
        {
            services.AddHttpContextAccessor();
            services.TryAddSingleton(TimeProvider.System);
            services.AddHealthChecks();

            services.AddHostedService<ExpiredQuizAttemptCleanupService>();
            services.AddHostedService<FileCleanupService>();
            services.AddHostedService<ExpiredRefreshTokenCleanupService>();

            services.AddScoped<ICourseService, CourseService>();
            services.AddScoped<ILessonService, LessonService>();
            services.AddScoped<IEnrollmentService, EnrollmentService>();
            services.AddScoped<IQuestionService, QuestionService>();
            services.AddScoped<IQuizService, QuizService>();
            services.AddScoped<IQuizAttemptService, QuizAttemptService>();
            services.AddScoped<ISectionService, SectionService>();
            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IFileService, FileService>();
            services.AddScoped<IAuthService, AuthService>();
            services.AddScoped<IAdminService, AdminService>();
            services.AddScoped<IAdminSessionService, AdminSessionService>();
            services.AddScoped<IRefreshTokenService, RefreshTokenService>();

            services.AddSingleton<ILoginThrottleService, LoginThrottleService>();
            services.AddSingleton<IHasher, Argon2Hasher>();
            services.AddSingleton<IRefreshTokenHasher, RefreshTokenHasher>();
            services.AddSingleton<IAttemptConcurrencyGate, AttemptConcurrencyGate>();
            services.AddSingleton<IPaginationPolicy, PaginationPolicy>();
            services.AddSingleton<IQuizShuffler, QuizShuffler>();

            services.AddScoped<IAuthHttpContext, AuthHttpContext>();
            services.AddScoped<ICurrentUser, CurrentUser>();
            services.AddScoped<ICourseAuthorization, CourseAuthorization>();

            services.AddSingleton<ITokenBlacklistService, TokenBlacklistService>();
            services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();

            return services;
        }

        public IServiceCollection AddApiLocalization()
        {
            services.AddLocalization();

            services.Configure<RequestLocalizationOptions>(options => {
                var supportedCultures = new[] {
                    new CultureInfo("en"),
                    new CultureInfo("cs")
                };

                options.DefaultRequestCulture = new RequestCulture("en", "en");
                options.SupportedCultures = supportedCultures;
                options.SupportedUICultures = supportedCultures;
                options.FallBackToParentCultures = true;
                options.FallBackToParentUICultures = true;

                options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
            });

            return services;
        }

        private void AddValidatedOptions<TOptions>() where TOptions : class =>
            services.AddOptions<TOptions>()
                .BindConfiguration(typeof(TOptions).Name)
                .ValidateDataAnnotations()
                .ValidateOnStart();
    }

    extension(IServiceProvider services) {
        public async Task InitializeDatabaseAsync(IHostEnvironment environment, CancellationToken ct)
        {
            await using var scope = services.CreateAsyncScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();

            await using var context = await factory.CreateDbContextAsync(ct);
            await context.Database.MigrateAsync(ct);

            if (environment.IsDevelopment())
            {
                var hasher = scope.ServiceProvider.GetRequiredService<IHasher>();
                await DbInitializer.SeedDevelopmentDataIfEmptyAsync(factory, hasher, environment, ct);
            }
        }
    }

    extension(ILoggingBuilder builder) {
        public ILoggingBuilder AddELearningLogger(IConfiguration cfg, LogLevel defaultMinLevel = LogLevel.Information)
        {
            var loggingSection = cfg.GetSection("Logging");
            builder.AddConfiguration(loggingSection.Exists() ? loggingSection : cfg);
            builder.SetMinimumLevel(defaultMinLevel);
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, ELearningLoggerProvider>());
            return builder;
        }
    }

    extension(WebApplication app) {
        public WebApplication InitializeDataProtectionKeyRing()
        {
            string dpKeyDirectory = ResolveAndEnsureDataProtectionKeyDirectory(app.Configuration);

            string lockFilePath = Path.Combine(dpKeyDirectory, ".keyring-init.lock");
            using var lockStream = AcquireExclusiveFileLock(lockFilePath, TimeSpan.FromSeconds(30));

            app.Services.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("NNPRO.DataProtection.KeyRingInitialization")
                .Protect("initialized");

            return app;
        }
    }

    private static string ResolveAndEnsureDataProtectionKeyDirectory(IConfiguration configuration)
    {
        string? dpKeyDirectory = configuration["DataProtection:KeyDirectory"];
        if (string.IsNullOrWhiteSpace(dpKeyDirectory))
            throw new InvalidOperationException("Data Protection requires a key directory in every environment.");

        dpKeyDirectory = ResolveDataProtectionPath(dpKeyDirectory);
        EnsurePrivateDirectory(dpKeyDirectory);
        return dpKeyDirectory;
    }

    private static string ResolveDataProtectionPath(string path)
    {
        if (Path.IsPathFullyQualified(path))
            return path;

        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, ".env")))
                return Path.GetFullPath(path, dir.FullName);

        return Path.GetFullPath(path);
    }

    private static FileStream AcquireExclusiveFileLock(string lockFilePath, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
            try
            {
                return new FileStream(lockFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex)
            {
                if (DateTime.UtcNow >= deadline)
                    throw new TimeoutException($"Timed out after {timeout.TotalSeconds:0.#} seconds waiting to acquire the Data Protection key ring lock at '{lockFilePath}'.", ex);

                Thread.Sleep(100);
            }
    }

    private static string? NormalizeClientIp(IPAddress? remoteIp)
    {
        if (remoteIp is null)
            return null;

        if (remoteIp.IsIPv4MappedToIPv6)
            return remoteIp.MapToIPv4().ToString();

        if (remoteIp.AddressFamily != AddressFamily.InterNetworkV6)
            return remoteIp.ToString();

        Span<byte> bytes = stackalloc byte[16];
        if (!remoteIp.TryWriteBytes(bytes, out _))
            return remoteIp.ToString();

        bytes[8..].Clear();
        return $"{new IPAddress(bytes)}/64";
    }

    private static void EnsurePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }

        Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}