using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;

namespace Backend.Extensions;

[ProviderAlias("ELearning")]
public sealed class ELearningLoggerProvider : ILoggerProvider, ISupportExternalScope {
    private readonly ConcurrentDictionary<string, Logger> _loggers = new(StringComparer.Ordinal);
    private readonly Channel<(DateOnly Date, string Line)> _channel;
    private readonly Task _writerTask;
    private readonly LogLevel _minLevel;
    private readonly TextWriter _consoleOutput;
    private readonly string _logDirectory;
    private readonly string _replicaId;
    private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();

    public ELearningLoggerProvider(LogLevel minLevel = LogLevel.Information, TextWriter? output = null, string? logDirectory = null)
    {
        _minLevel = minLevel;
        _consoleOutput = output ?? Console.Out;
        _logDirectory = logDirectory ?? (Environment.GetEnvironmentVariable("LOG_DIR") is { Length: > 0 } dir ? dir : Path.Combine(AppContext.BaseDirectory, "logs"));
        _replicaId = ResolveReplicaId();

        _channel = Channel.CreateBounded<(DateOnly, string)>(new BoundedChannelOptions(10_000) {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        _writerTask = Task.Run(ProcessFileQueueAsync);
    }

    public ILogger CreateLogger(string categoryName) => _loggers.GetOrAdd(categoryName, name => new Logger(name, _minLevel, _replicaId, _consoleOutput, EnqueueFileLog, () => _scopeProvider));

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;

    private void EnqueueFileLog(DateOnly date, string line) => _channel.Writer.TryWrite((date, line));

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
                            writer = new StreamWriter(path, append: true, Encoding.UTF8);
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
                                // ignore 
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
                        // ignore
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
                    // ignore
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

    public void Dispose()
    {
        _loggers.Clear();
        _channel.Writer.TryComplete();
        _writerTask.Wait(TimeSpan.FromSeconds(5));
    }
}