using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Backend.Tests;

public class TokenBlacklistTests {
    private static TokenBlacklistService CreateService()
    {
        IDistributedCache cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        return new TokenBlacklistService(cache, NullLogger<TokenBlacklistService>.Instance);
    }

    [Fact]
    public async Task Blacklist_then_detect_active_jti()
    {
        var service = CreateService();

        await service.BlacklistTokenAsync("active-jti", TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);

        Assert.True(await service.IsBlacklistedAsync("active-jti", TestContext.Current.CancellationToken));
        Assert.False(await service.IsBlacklistedAsync("unknown-jti", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Empty_or_expired_tokens_are_ignored()
    {
        var service = CreateService();

        await service.BlacklistTokenAsync("", TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);
        await service.BlacklistTokenAsync("   ", TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);
        await service.BlacklistTokenAsync("expired-jti", TimeSpan.Zero, TestContext.Current.CancellationToken);
        await service.BlacklistTokenAsync("negative-jti", TimeSpan.FromSeconds(-1), TestContext.Current.CancellationToken);

        Assert.False(await service.IsBlacklistedAsync("", TestContext.Current.CancellationToken));
        Assert.False(await service.IsBlacklistedAsync("expired-jti", TestContext.Current.CancellationToken));
        Assert.False(await service.IsBlacklistedAsync("negative-jti", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task BlacklistAccessTokens_dedupes_and_skips_already_expired()
    {
        var fake = new RecordingBlacklist();
        var now = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        var fallback = TimeSpan.FromMinutes(10);

        (string JwtId, DateTime CreatedAtUtc, DateTime? AccessTokenExpiresAtUtc)[] tokens = [
            ("jti-1", now.AddMinutes(-2), now.AddMinutes(8)),
            ("jti-1", now.AddMinutes(-1), now.AddMinutes(9)), // duplicate
            ("jti-fallback", now.AddMinutes(-3), null),
            ("jti-expired", now.AddMinutes(-15), null),
            ("jti-done", now.AddMinutes(-5), now)
        ];

        await fake.BlacklistAccessTokensAsync(tokens, now, fallback, CancellationToken.None);

        Assert.Equal(2, fake.Calls.Count);
        Assert.Contains(fake.Calls, c => c.JwtId == "jti-1" && c.Lifetime == TimeSpan.FromMinutes(8));
        Assert.Contains(fake.Calls, c => c.JwtId == "jti-fallback" && c.Lifetime == TimeSpan.FromMinutes(7));
        Assert.DoesNotContain(fake.Calls, c => c.JwtId == "jti-expired");
        Assert.DoesNotContain(fake.Calls, c => c.JwtId == "jti-done");
    }

    private sealed class RecordingBlacklist : ITokenBlacklistService {
        public List<(string JwtId, TimeSpan Lifetime)> Calls { get; } = [];

        public Task BlacklistTokenAsync(string jwtId, TimeSpan remainingLifetime, CancellationToken ct = default)
        {
            Calls.Add((jwtId, remainingLifetime));
            return Task.CompletedTask;
        }

        public Task<bool> IsBlacklistedAsync(string jwtId, CancellationToken ct = default) => Task.FromResult(false);
    }
}