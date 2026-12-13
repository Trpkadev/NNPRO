using System.Net;
using Backend.Services.Collaborators.Interfaces;
using StackExchange.Redis;

namespace Backend.Services.Collaborators;

public sealed class LoginThrottleService(IConnectionMultiplexer redis) : ILoginThrottleService {
    private const string KeyPrefix = "Elearning_auth:fail:";

    private const string IncrementManyScript = """
                                               for i = 1, #KEYS do
                                                   local current = redis.call('INCR', KEYS[i])
                                                   if current == 1 or redis.call('PTTL', KEYS[i]) < 0 then
                                                       redis.call('PEXPIRE', KEYS[i], ARGV[1])
                                                   end
                                               end
                                               """;

    private readonly IDatabase _db = redis.GetDatabase();

    public async Task<bool> IsBlockedAsync(string? username, string? email, string? clientIp, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        List<(RedisKey Key, int Limit)> checks = new(3);

        if (!string.IsNullOrWhiteSpace(username))
            checks.Add((GetUsernameKey(username), ILoginThrottleService.MaxAccountFailures));

        if (!string.IsNullOrWhiteSpace(email))
            checks.Add((GetEmailKey(email), ILoginThrottleService.MaxAccountFailures));

        if (!string.IsNullOrWhiteSpace(clientIp))
            checks.Add((GetIpKey(clientIp), ILoginThrottleService.MaxIpFailures));

        if (checks.Count == 0)
            return false;

        RedisKey[] keys = [.. checks.Select(c => c.Key)];
        var values = await _db.StringGetAsync(keys);

        for (int i = 0; i < checks.Count; i++)
            if (values[i].TryParse(out int count) && count >= checks[i].Limit)
                return true;

        return false;
    }

    public async Task<bool> IsUserBlockedAsync(uint userId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var value = await _db.StringGetAsync(GetUserIdKey(userId));
        return value.TryParse(out int count) && count >= ILoginThrottleService.MaxAccountFailures;
    }

    public async Task RecordFailureAsync(string? username, string? email, uint? userId, string? clientIp, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        List<RedisKey> keys = new(4);

        if (!string.IsNullOrWhiteSpace(username))
            keys.Add(GetUsernameKey(username));

        if (!string.IsNullOrWhiteSpace(email))
            keys.Add(GetEmailKey(email));

        if (userId.HasValue)
            keys.Add(GetUserIdKey(userId.Value));

        if (!string.IsNullOrWhiteSpace(clientIp))
            keys.Add(GetIpKey(clientIp));

        if (keys.Count == 0)
            return;

        long ttlMs = (long)ILoginThrottleService.LockoutWindow.TotalMilliseconds;
        await _db.ScriptEvaluateAsync(IncrementManyScript, [.. keys], [ttlMs]);
    }

    public async Task ResetAccountAsync(string username, string email, uint userId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        await _db.KeyDeleteAsync([
            GetUsernameKey(username),
            GetEmailKey(email),
            GetUserIdKey(userId)
        ]);
    }

    private static RedisKey GetUsernameKey(string username) => $"{KeyPrefix}user:{username.Trim().ToLowerInvariant()}";

    private static RedisKey GetEmailKey(string email) => $"{KeyPrefix}email:{email.Trim().ToLowerInvariant()}";

    private static RedisKey GetUserIdKey(uint userId) => $"{KeyPrefix}uid:{userId}";

    private static RedisKey GetIpKey(string ip)
    {
        string trimmed = ip.Trim();
        string normalized = IPAddress.TryParse(trimmed, out var parsed)
            ? parsed.ToString()
            : trimmed.ToLowerInvariant();

        return $"{KeyPrefix}ip:{normalized}";
    }
}