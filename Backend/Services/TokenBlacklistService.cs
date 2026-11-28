using Backend.Logging;
using Backend.Services.Interfaces;
using Microsoft.Extensions.Caching.Distributed;

namespace Backend.Services;

public class TokenBlacklistService(IDistributedCache cache, ILogger<TokenBlacklistService> logger) : ITokenBlacklistService {
    private const string KeyPrefix = "jwt:blacklist:";
    private static readonly byte[] BlacklistedMarker = [1];

    public async Task BlacklistTokenAsync(string jwtId, TimeSpan remainingLifetime, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jwtId))
            return;

        if (remainingLifetime <= TimeSpan.Zero)
        {
            logger.TokenBlacklistSkipped(jwtId, remainingLifetime);
            return;
        }

        await cache.SetAsync(
            KeyPrefix + jwtId,
            BlacklistedMarker,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = remainingLifetime },
            ct);

        logger.TokenBlacklisted(jwtId, remainingLifetime);
    }

    public async Task<bool> IsBlacklistedAsync(string jwtId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jwtId))
            return false;

        bool isBlacklisted = await cache.GetAsync(KeyPrefix + jwtId, ct) is not null;
        if (isBlacklisted)
            logger.BlacklistedTokenDetected(jwtId);

        return isBlacklisted;
    }
}