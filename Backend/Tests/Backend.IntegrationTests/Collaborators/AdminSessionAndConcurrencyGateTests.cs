using Backend.Configuration;
using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Backend.Services.UseCases;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.Collaborators;

[Collection(IntegrationTestCollection.Name)]
public sealed class AdminSessionAndConcurrencyGateTests(IntegrationTestFixture fixture) {
    private TokenBlacklistService CreateRealRedisBlacklist()
    {
        var cache = new RedisCache(Options.Create(new RedisCacheOptions {
            Configuration = fixture.RedisConnectionString,
            InstanceName = "Elearning_"
        }));
        return new TokenBlacklistService(cache, NullLogger<TokenBlacklistService>.Instance);
    }

    [Fact]
    public async Task TokenBlacklistService_WithRealRedis_PersistsAndExpiresEntries()
    {
        await fixture.ResetStateAsync();
        var blacklist = CreateRealRedisBlacklist();

        (await blacklist.IsBlacklistedAsync("redis-jti-1")).ShouldBeFalse();
        await blacklist.BlacklistTokenAsync("redis-jti-1", TimeSpan.FromMinutes(2));
        (await blacklist.IsBlacklistedAsync("redis-jti-1")).ShouldBeTrue();

        // Short TTL entry expires in Redis (StackExchangeRedisCache uses whole-second TTLs)
        await blacklist.BlacklistTokenAsync("redis-jti-short", TimeSpan.FromSeconds(1));
        (await blacklist.IsBlacklistedAsync("redis-jti-short")).ShouldBeTrue();
        await Task.Delay(1250);
        (await blacklist.IsBlacklistedAsync("redis-jti-short")).ShouldBeFalse();
    }

    [Fact]
    public async Task AttemptConcurrencyGate_SerializesSameKeyAllowsDifferentKeysAndIsIdempotentOnDispose()
    {
        await fixture.ResetStateAsync();
        var gate = new AttemptConcurrencyGate(fixture.CreateDbContextFactory());

        await using var lease1 = await gate.EnterAsync(userId: 1, quizId: 10, CancellationToken.None);

        // Different (userId, quizId) acquires immediately without blocking
        await using (var leaseOther = await gate.EnterAsync(userId: 2, quizId: 10, CancellationToken.None))
        {
            leaseOther.ShouldNotBeNull();
        }

        // Same key waits until lease1 is released
        var waiterStarted = new TaskCompletionSource();
        var waiterAcquired = new TaskCompletionSource();
        var waiterTask = Task.Run(async () => {
            waiterStarted.SetResult();
            await using var lease2 = await gate.EnterAsync(userId: 1, quizId: 10, CancellationToken.None);
            waiterAcquired.SetResult();
        });

        await waiterStarted.Task;
        await Task.Delay(100);
        waiterAcquired.Task.IsCompleted.ShouldBeFalse();

        // Cancellation while waiting throws OperationCanceledException cleanly
        using var cancelCts = new CancellationTokenSource(50);
        await Should.ThrowAsync<OperationCanceledException>(() => gate.EnterAsync(userId: 1, quizId: 10, cancelCts.Token));

        // Disposing lease1 (twice to verify idempotency) unblocks waiter
        await lease1.DisposeAsync();
        await lease1.DisposeAsync();

        await waiterTask.WaitAsync(TimeSpan.FromSeconds(5));
        waiterAcquired.Task.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task AdminSessionService_ListsFiltersSortsRevokesAndBlacklistsOnRoleChange()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 8, 1, 12, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var user = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);

        var family1 = Guid.NewGuid();
        var family2 = Guid.NewGuid();
        db.RefreshTokens.AddRange(
            new RefreshToken {
                TokenHash = "HASH_ACTIVE_1",
                JwtId = "jti-active-1",
                TokenFamilyId = family1,
                UserId = user.Id,
                CreatedAtUtc = now.UtcDateTime.AddMinutes(-5),
                ExpiresAtUtc = now.UtcDateTime.AddHours(10),
                AccessTokenExpiresAtUtc = now.UtcDateTime.AddMinutes(5),
                DeviceName = "Laptop"
            },
            new RefreshToken {
                TokenHash = "HASH_ACTIVE_2",
                JwtId = "jti-active-2",
                TokenFamilyId = family2,
                UserId = user.Id,
                CreatedAtUtc = now.UtcDateTime.AddMinutes(-1),
                ExpiresAtUtc = now.UtcDateTime.AddHours(10),
                AccessTokenExpiresAtUtc = null, // uses fallback lifetime
                DeviceName = "Phone"
            },
            new RefreshToken {
                TokenHash = "HASH_REVOKED",
                JwtId = "jti-revoked",
                TokenFamilyId = Guid.NewGuid(),
                UserId = user.Id,
                CreatedAtUtc = now.UtcDateTime.AddMinutes(-10),
                ExpiresAtUtc = now.UtcDateTime.AddHours(10),
                RevokedAtUtc = now.UtcDateTime.AddMinutes(-8)
            },
            new RefreshToken {
                TokenHash = "HASH_EXPIRED",
                JwtId = "jti-expired",
                TokenFamilyId = Guid.NewGuid(),
                UserId = user.Id,
                CreatedAtUtc = now.UtcDateTime.AddHours(-5),
                ExpiresAtUtc = now.UtcDateTime.AddHours(-1)
            });
        await db.SaveChangesAsync();

        var jwtOptions = Options.Create(new JwtOptions {
            SecretKey = BackendWebApplicationFactory.TestJwtSecretKey,
            Issuer = BackendWebApplicationFactory.TestJwtIssuer,
            Audience = BackendWebApplicationFactory.TestJwtAudience,
            AccessTokenExpirationMinutes = 10,
            RefreshTokenExpirationDays = 1
        });
        var blacklist = CreateRealRedisBlacklist();
        var refreshTokenService = new RefreshTokenService(
            db,
            NullLogger<RefreshTokenService>.Instance,
            jwtOptions,
            fakeTime,
            blacklist,
            new JwtTokenGenerator(jwtOptions, NullLogger<JwtTokenGenerator>.Instance, fakeTime),
            new RefreshTokenHasher());

        var sut = new AdminSessionService(
            db,
            new PaginationPolicy(Options.Create(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 50 })),
            jwtOptions,
            fakeTime,
            blacklist,
            refreshTokenService);

        // Default sort is CreatedAtUtc descending -> family2 first, then family1
        var (sessions, _) = await sut.GetSessionsAsync(user.Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        sessions.Select(s => s.SessionId).ShouldBe([family2, family1]);

        // Filter & sort by API property name "SessionId" mapped to TokenFamilyId
        var (filtered, _) = await sut.GetSessionsAsync(
            user.Id,
            new RequestQuery {
                Page = 1,
                PageSize = 10,
                SortBy = "SessionId",
                Filters = new Dictionary<string, string> { ["sessionId"] = family1.ToString() }
            },
            CancellationToken.None);
        filtered.ShouldHaveSingleItem().DeviceName.ShouldBe("Laptop");

        // Unknown user -> 404
        (await Should.ThrowAsync<ServiceException>(() =>
            sut.GetSessionsAsync(999999, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None)))
            .StatusCode.ShouldBe(404);

        // Revoke single unknown session for existing user -> false; unknown user -> 404
        (await sut.RevokeSessionAsync(user.Id, Guid.NewGuid(), "127.0.0.1", CancellationToken.None)).ShouldBeFalse();
        (await Should.ThrowAsync<ServiceException>(() =>
            sut.RevokeSessionAsync(999999, Guid.NewGuid(), "127.0.0.1", CancellationToken.None)))
            .StatusCode.ShouldBe(404);

        // Revoke session family1 -> true & blacklists jti-active-1
        (await sut.RevokeSessionAsync(user.Id, family1, "127.0.0.1", CancellationToken.None)).ShouldBeTrue();
        (await blacklist.IsBlacklistedAsync("jti-active-1")).ShouldBeTrue();

        // BlacklistAccessTokensOnRoleChangeAsync blacklists remaining live token (including fallback lifetime)
        await sut.BlacklistAccessTokensOnRoleChangeAsync(user.Id, now.UtcDateTime, CancellationToken.None);
        (await blacklist.IsBlacklistedAsync("jti-active-2")).ShouldBeTrue();
        (await blacklist.IsBlacklistedAsync("jti-expired")).ShouldBeFalse();

        // RevokeAllSessionsAsync revokes remaining session
        (await sut.RevokeAllSessionsAsync(user.Id, "127.0.0.1", CancellationToken.None)).ShouldBeTrue();
        var (remaining, _) = await sut.GetSessionsAsync(user.Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        remaining.ShouldBeEmpty();
    }
}
