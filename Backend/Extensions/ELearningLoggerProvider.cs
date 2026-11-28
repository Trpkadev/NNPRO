using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;

namespace Backend.Extensions;

[ProviderAlias("ELearning")]
public sealed class ELearningLoggerProvider : ILoggerProvider, ISupportExternalScope, IAsyncDisposable {
    private readonly Channel<(DateOnly Date, string Line)> _channel;
    private readonly string _logDirectory;
    private readonly ConcurrentDictionary<string, Logger> _loggers = new(StringComparer.Ordinal);
    private readonly string _replicaId;
    private readonly Task _writerTask;
    private int _disposed;

    public ELearningLoggerProvider(TextWriter? output = null, string? logDirectory = null)
    {
        ConsoleOutput = output is null ? Console.Out : TextWriter.Synchronized(output);
        _logDirectory = logDirectory ?? (Environment.GetEnvironmentVariable("LOG_DIR") is { Length: > 0 } dir ? dir : Path.Combine(AppContext.BaseDirectory, "logs"));
        _replicaId = ResolveReplicaId();

        _channel = Channel.CreateBounded<(DateOnly, string)>(new BoundedChannelOptions(10_000) {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        _writerTask = Task.Run(ProcessFileQueueAsync);
    }

    internal TextWriter ConsoleOutput { get; }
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
            // Nezablokovat vypnutí aplikace při zaseknutém I/O
        }
    }

    public ILogger CreateLogger(string categoryName) => _loggers.GetOrAdd(categoryName, name => new Logger(name, _replicaId, this));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _loggers.Clear();
        _channel.Writer.TryComplete();
        _writerTask.Wait(TimeSpan.FromSeconds(5));
    }

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => ScopeProvider = scopeProvider;

    internal void EnqueueFileLog(DateOnly date, string line) => _channel.Writer.TryWrite((date, line));

    private async Task ProcessFileQueueAsync()
    {
        DateOnly currentDate = default;
        StreamWriter? writer = null;
        bool writeFailed = false;

        try
        {
            while (await _channel.Reader.WaitToReadAsync())
            {
                while (_channel.Reader.TryRead(out var entry))
                {
                    try
                    {
                        if (writer is null || currentDate != entry.Date)
                        {
                            if (writer is not null)
                                await writer.DisposeAsync();

                            Directory.CreateDirectory(_logDirectory);
                            string path = Path.Combine(_logDirectory, $"{entry.Date:yyyyMMdd}-{_replicaId}.log");
                            FileStream stream = new(path, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, true);
                            writer = new StreamWriter(stream, Encoding.UTF8);
                            currentDate = entry.Date;
                        }

                        await writer.WriteLineAsync(entry.Line);
                        writeFailed = false;
                    }
                    catch (Exception ex)
                    {
                        if (writer is not null)
                        {
                            try
                            {
                                await writer.DisposeAsync();
                            }
                            catch
                            {
                                /* ignore */
                            }

                            writer = null;
                        }

                        if (!writeFailed)
                        {
                            writeFailed = true;
                            await Console.Error.WriteLineAsync($"[WRN] Failed to write log entry to '{_logDirectory}': {ex.Message}");
                        }
                    }
                }

                if (writer is null)
                    continue;

                try
                {
                    await writer.FlushAsync();
                }
                catch
                {
                    try
                    {
                        await writer.DisposeAsync();
                    }
                    catch
                    {
                        /* ignore */
                    }

                    writer = null;
                }
            }
        }
        finally
        {
            if (writer is not null)
                try
                {
                    await writer.DisposeAsync();
                }
                catch
                {
                    /* ignore */
                }
        }
    }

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