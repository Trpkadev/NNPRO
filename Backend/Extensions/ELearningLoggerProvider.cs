using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;

namespace Backend.Extensions;

[ProviderAlias("ELearning")]
public sealed class ELearningLoggerProvider : ILoggerProvider, ISupportExternalScope, IAsyncDisposable {
    private const int LogRetentionDays = 14;
    private const int MaxDailySegments = 10;
    private const long StandardDailyLimitBytes = 45L * 1024 * 1024;
    private const long MaxDailyFileSizeBytes = 50L * 1024 * 1024;

    private readonly Channel<(DateOnly Date, LogLevel Level, int EventId, string Line)> _channel;
    private readonly string _logDirectory;
    private readonly ConcurrentDictionary<string, Logger> _loggers = new(StringComparer.Ordinal);
    private readonly string _replicaId;
    private readonly TimeProvider _timeProvider;
    private readonly Task _writerTask;
    private int _disposed;


    public ELearningLoggerProvider(TimeProvider timeProvider, TextWriter? output = null, string? logDirectory = null)
    {
        ConsoleOutput = output is null ? Console.Out : TextWriter.Synchronized(output);
        _logDirectory = logDirectory ?? (Environment.GetEnvironmentVariable("LOG_DIR") is { Length: > 0 } dir ? dir : Path.Combine(AppContext.BaseDirectory, "logs"));
        _replicaId = ResolveReplicaId();
        _timeProvider = timeProvider;

        _channel = Channel.CreateBounded<(DateOnly, LogLevel, int, string)>(new BoundedChannelOptions(10_000) {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        _writerTask = Task.Run(ProcessFileQueueAsync);
    }

    private TextWriter ConsoleOutput { get; }
    internal IExternalScopeProvider ScopeProvider { get; private set; } = new LoggerExternalScopeProvider();

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _loggers.Clear();
        _channel.Writer.TryComplete();
        try
        {
            await _writerTask.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (TimeoutException)
        {
            // Don't prevent closing the app while I/O frozen
        }
    }

    public ILogger CreateLogger(string categoryName) => _loggers.GetOrAdd(categoryName, name => new Logger(name, _replicaId, _timeProvider, this));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _loggers.Clear();
        _channel.Writer.TryComplete();
        _writerTask.Wait(TimeSpan.FromSeconds(5));
    }

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => ScopeProvider = scopeProvider;

    internal void EnqueueFileLog(DateOnly date, LogLevel logLevel, int eventId, string line) => _channel.Writer.TryWrite((date, logLevel, eventId, line));

    private static bool IsAuditEvent(int eventId) => eventId is >= 9000 and < 10000 or >= 11000 and < 12000;

    private async Task ProcessFileQueueAsync()
    {
        DateOnly currentDate = default;
        StreamWriter? writer = null;
        long currentFileBytes = 0;
        bool fileWriteFailed = false;
        bool consoleWriteFailed = false;
        bool standardQuotaWarned = false;
        bool sizeLimitWarned = false;
        int currentSegment = 0;

        try
        {
            while (await _channel.Reader.WaitToReadAsync())
            {
                while (_channel.Reader.TryRead(out var entry))
                {
                    if (!consoleWriteFailed)
                        try
                        {
                            await ConsoleOutput.WriteLineAsync(entry.Line);
                        }
                        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                        {
                            consoleWriteFailed = true;
                        }

                    try
                    {
                        if (writer is null || currentDate != entry.Date)
                        {
                            await SafeDisposeAsync(writer);

                            Directory.CreateDirectory(_logDirectory);
                            CleanupOldLogs();

                            currentSegment = ResolveInitialSegment(_logDirectory, entry.Date, _replicaId);
                            var stream = OpenSegmentStream(_logDirectory, entry.Date, _replicaId, currentSegment);
                            currentFileBytes = stream.Length;
                            writer = new StreamWriter(stream, Encoding.UTF8);
                            currentDate = entry.Date;
                            standardQuotaWarned = false;
                            sizeLimitWarned = false;
                        }

                        int entryBytes = Encoding.UTF8.GetByteCount(entry.Line) + Environment.NewLine.Length;
                        bool bypassStandardQuota = entry.Level >= LogLevel.Warning || IsAuditEvent(entry.EventId);

                        if (!bypassStandardQuota && (currentSegment > 0 || currentFileBytes + entryBytes > StandardDailyLimitBytes))
                        {
                            if (!standardQuotaWarned)
                            {
                                standardQuotaWarned = true;
                                string warningLine = $"[{_timeProvider.GetUtcNow():O}] [{_replicaId}] [WRN] Standard daily log quota ({StandardDailyLimitBytes} bytes) reached in '{_logDirectory}'; suppressing logs below Warning.";
                                int warningBytes = Encoding.UTF8.GetByteCount(warningLine) + Environment.NewLine.Length;
                                if (currentFileBytes + warningBytes <= MaxDailyFileSizeBytes)
                                {
                                    await writer.WriteLineAsync(warningLine);
                                    currentFileBytes += warningBytes;
                                }

                                try
                                {
                                    await Console.Error.WriteLineAsync(warningLine);
                                }
                                catch (Exception consoleEx) when (consoleEx is IOException or ObjectDisposedException)
                                {
                                    // stderr not available
                                }
                            }

                            continue;
                        }

                        if (currentFileBytes + entryBytes > MaxDailyFileSizeBytes)
                        {
                            if (currentSegment + 1 < MaxDailySegments)
                            {
                                await writer.DisposeAsync();
                                currentSegment++;
                                var nextStream = OpenSegmentStream(_logDirectory, entry.Date, _replicaId, currentSegment);
                                currentFileBytes = nextStream.Length;
                                writer = new StreamWriter(nextStream, Encoding.UTF8);
                            }
                            else
                            {
                                if (!sizeLimitWarned)
                                {
                                    sizeLimitWarned = true;
                                    try
                                    {
                                        await Console.Error.WriteLineAsync($"[WRN] Daily log file size limit ({MaxDailyFileSizeBytes} bytes) reached in '{_logDirectory}'.");
                                    }
                                    catch (Exception consoleEx) when (consoleEx is IOException or ObjectDisposedException)
                                    {
                                        // stderr not available
                                    }
                                }

                                continue;
                            }
                        }

                        await writer.WriteLineAsync(entry.Line);
                        currentFileBytes += entryBytes;
                        fileWriteFailed = false;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                    {
                        writer = await SafeDisposeAsync(writer);

                        if (!fileWriteFailed)
                        {
                            fileWriteFailed = true;
                            try
                            {
                                await Console.Error.WriteLineAsync($"[WRN] Failed to write log entry to '{_logDirectory}': {ex.Message}");
                            }
                            catch (Exception consoleEx) when (consoleEx is IOException or ObjectDisposedException)
                            {
                                // stderr not available
                            }
                        }
                    }
                }

                if (writer is null)
                    continue;

                try
                {
                    await writer.FlushAsync();
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    writer = await SafeDisposeAsync(writer);
                }
            }
        }
        finally
        {
            await SafeDisposeAsync(writer);
        }
    }

    private void CleanupOldLogs()
    {
        try
        {
            var cutoffUtc = _timeProvider.GetUtcNow().AddDays(-LogRetentionDays);
            foreach (string filePath in Directory.EnumerateFiles(_logDirectory, "*.log"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(filePath) < cutoffUtc)
                        File.Delete(filePath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Ignore files currently in use by another replica or transient I/O errors
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Skip retention cleanup for this cycle if directory enumeration fails
        }
    }

    private static int ResolveInitialSegment(string logDirectory, DateOnly date, string replicaId)
    {
        int segment = 0;
        while (segment + 1 < MaxDailySegments && File.Exists(GetLogFilePath(logDirectory, date, replicaId, segment + 1)))
            segment++;

        return segment;
    }

    private async static ValueTask<StreamWriter?> SafeDisposeAsync(StreamWriter? writer)
    {
        if (writer is null)
            return null;

        try
        {
            await writer.DisposeAsync();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // Expected error while flushing corrupted/detached stream
        }

        return null;
    }

    private static string GetLogFilePath(string logDirectory, DateOnly date, string replicaId, int segment) =>
        segment == 0
            ? Path.Combine(logDirectory, $"app-{date:yyyy-MM-dd}-{replicaId}.log")
            : Path.Combine(logDirectory, $"app-{date:yyyy-MM-dd}-{replicaId}.{segment}.log");

    private static FileStream OpenSegmentStream(string logDirectory, DateOnly date, string replicaId, int segment) => new(GetLogFilePath(logDirectory, date, replicaId, segment), FileMode.Append, FileAccess.Write, FileShare.Read, 4096, true);

    private static string ResolveReplicaId()
    {
        string? rawId = Environment.GetEnvironmentVariable("REPLICA_ID");
        if (string.IsNullOrWhiteSpace(rawId))
            rawId = Environment.MachineName;

        if (string.IsNullOrWhiteSpace(rawId))
            return Guid.NewGuid().ToString("N")[..8];

        char[] invalidChars = Path.GetInvalidFileNameChars();
        string sanitized = string.Concat(rawId.Trim().Select(ch => invalidChars.Contains(ch) ? '_' : ch));
        return string.IsNullOrEmpty(sanitized) ? Guid.NewGuid().ToString("N")[..8] : sanitized;
    }
}