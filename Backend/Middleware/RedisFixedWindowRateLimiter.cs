using System.Diagnostics;
using System.Threading.RateLimiting;
using StackExchange.Redis;

namespace Backend.Middleware;

public sealed class RedisFixedWindowRateLimiter(IConnectionMultiplexer redis, string keyPrefix, string partitionKey, int permitLimit, TimeSpan window) : RateLimiter {
    private const string Script = """
                                  local current = redis.call('INCRBY', KEYS[1], ARGV[2])
                                  local ttl = redis.call('PTTL', KEYS[1])
                                  if current == tonumber(ARGV[2]) or ttl < 0 then
                                      redis.call('PEXPIRE', KEYS[1], ARGV[1])
                                      ttl = tonumber(ARGV[1])
                                  end
                                  return { current, ttl }
                                  """;

    private readonly IDatabase _db = redis.GetDatabase();
    private readonly RedisKey _redisKey = $"${keyPrefix}{partitionKey}";
    private readonly long _windowMs = (long)window.TotalMilliseconds;
    private FixedWindowRateLimiter? _fallbackLimiter;
    private long _lastActivityTimestamp = Stopwatch.GetTimestamp();

    public override TimeSpan? IdleDuration => Stopwatch.GetElapsedTime(_lastActivityTimestamp);

    public override RateLimiterStatistics? GetStatistics() => null;

    protected override RateLimitLease AttemptAcquireCore(int permitCount) => AcquireAsyncCore(permitCount, CancellationToken.None).AsTask().GetAwaiter().GetResult();

    protected async override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
    {
        Volatile.Write(ref _lastActivityTimestamp, Stopwatch.GetTimestamp());

        if (permitCount <= 0)
            return new RedisLease(true, null);

        try
        {
            var rawResult = (RedisResult[]?)await _db.ScriptEvaluateAsync(Script, [_redisKey], [_windowMs, permitCount]);
            long current = rawResult is { Length: >= 1 } ? (long)rawResult[0] : 1;
            long ttlMs = rawResult is { Length: >= 2 } ? (long)rawResult[1] : _windowMs;

            return current <= permitLimit
                ? new RedisLease(true, null)
                : new RedisLease(false, TimeSpan.FromMilliseconds(Math.Max(ttlMs, 1000)));
        }
        catch (RedisException)
        {
            var fallback = LazyInitializer.EnsureInitialized(ref _fallbackLimiter, () => new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0
            }));

            return await fallback.AcquireAsync(permitCount, cancellationToken);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _fallbackLimiter?.Dispose();

        base.Dispose(disposing);
    }

    private sealed class RedisLease(bool isAcquired, TimeSpan? retryAfter) : RateLimitLease {
        public override bool IsAcquired => isAcquired;

        public override IEnumerable<string> MetadataNames => retryAfter.HasValue ? [MetadataName.RetryAfter.Name] : [];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (retryAfter.HasValue && string.Equals(metadataName, MetadataName.RetryAfter.Name, StringComparison.Ordinal))
            {
                metadata = retryAfter.Value;
                return true;
            }

            metadata = null;
            return false;
        }
    }
}