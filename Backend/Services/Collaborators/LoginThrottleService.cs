using System.Globalization;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.Caching.Distributed;

namespace Backend.Services.Collaborators;

public sealed class LoginThrottleService(IDistributedCache cache) : ILoginThrottleService {
    public async Task<bool> IsBlockedAsync(string? username, string? email, string? clientIp, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(username) && await GetCountAsync(GetUsernameKey(username), ct) >= ILoginThrottleService.MaxAccountFailures)
            return true;

        if (!string.IsNullOrWhiteSpace(email) && await GetCountAsync(GetEmailKey(email), ct) >= ILoginThrottleService.MaxAccountFailures)
            return true;

        return !string.IsNullOrWhiteSpace(clientIp) && await GetCountAsync(GetIpKey(clientIp), ct) >= ILoginThrottleService.MaxIpFailures;
    }

    public async Task<bool> IsUserBlockedAsync(uint userId, CancellationToken ct) => await GetCountAsync(GetUserIdKey(userId), ct) >= ILoginThrottleService.MaxAccountFailures;

    public async Task RecordFailureAsync(string? username, string? email, uint? userId, string? clientIp, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(username))
            await IncrementAsync(GetUsernameKey(username), ct);

        if (!string.IsNullOrWhiteSpace(email))
            await IncrementAsync(GetEmailKey(email), ct);

        if (userId.HasValue)
            await IncrementAsync(GetUserIdKey(userId.Value), ct);

        if (!string.IsNullOrWhiteSpace(clientIp))
            await IncrementAsync(GetIpKey(clientIp), ct);
    }

    public async Task ResetAccountAsync(string username, string email, uint userId, CancellationToken ct)
    {
        await cache.RemoveAsync(GetUsernameKey(username), ct);
        await cache.RemoveAsync(GetEmailKey(email), ct);
        await cache.RemoveAsync(GetUserIdKey(userId), ct);
    }

    private async Task<int> GetCountAsync(string key, CancellationToken ct)
    {
        string? raw = await cache.GetStringAsync(key, ct);
        return int.TryParse(raw, CultureInfo.InvariantCulture, out int count) ? count : 0;
    }

    private async Task IncrementAsync(string key, CancellationToken ct)
    {
        int current = await GetCountAsync(key, ct);
        await cache.SetStringAsync(key,
            (current + 1).ToString(CultureInfo.InvariantCulture),
            new DistributedCacheEntryOptions {
                AbsoluteExpirationRelativeToNow = ILoginThrottleService.LockoutWindow
            },
            ct);
    }

    private static string GetUsernameKey(string username) => $"auth:fail:user:{username.Trim().ToLowerInvariant()}";

    private static string GetEmailKey(string email) => $"auth:fail:email:{email.Trim().ToLowerInvariant()}";

    private static string GetUserIdKey(uint userId) => $"auth:fail:uid:{userId}";

    private static string GetIpKey(string ip) => $"auth:fail:ip:{ip.Trim()}";
}