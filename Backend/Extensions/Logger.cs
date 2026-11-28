using System.Globalization;
using System.Text;

namespace Backend.Extensions;

public sealed class Logger(
    string categoryName,
    LogLevel minLevel = LogLevel.Information,
    IExternalScopeProvider? scopeProvider = null,
    TextWriter? output = null) : ILogger {
    private static readonly Lock WriteLock = new();

    private static readonly string LogDirectory = Environment.GetEnvironmentVariable("LOG_DIR") is { Length: > 0 } dir ? dir : Path.Combine(AppContext.BaseDirectory, "logs");
    private static readonly string ReplicaId = ResolveReplicaId();
    private static DateOnly _currentLogDate;
    private static StreamWriter? _fileWriter;
    private readonly TextWriter _output = output ?? Console.Out;

    private readonly IExternalScopeProvider _scopeProvider = scopeProvider ?? new LoggerExternalScopeProvider();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => _scopeProvider.Push(state);

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minLevel;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
            return;

        ArgumentNullException.ThrowIfNull(formatter);

        string message = formatter(state, exception).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

        if (string.IsNullOrEmpty(message) && exception is null)
            return;

        var nowUtc = DateTimeOffset.UtcNow;

        StringBuilder builder = new();
        builder.Append(nowUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
            .Append(" [")
            .Append(FormatLogLevel(logLevel))
            .Append("] [")
            .Append(ReplicaId)
            .Append("] ");

        if (eventId.Id != 0)
            builder.Append('(').Append(eventId.Id).Append(") ");

        builder.Append(categoryName)
            .Append(": ")
            .Append(message);

        AppendScopes(builder);
        AppendStructuredState(builder, state);

        if (exception is not null)
            builder.AppendLine().Append(exception);

        string formattedLine = builder.ToString();
        lock (WriteLock)
        {
            _output.WriteLine(formattedLine);
            WriteToFile(nowUtc, formattedLine);
        }
    }

    private static void WriteToFile(DateTimeOffset timestampUtc, string line)
    {
        var logDate = DateOnly.FromDateTime(timestampUtc.UtcDateTime);
        if (_fileWriter is null || _currentLogDate != logDate)
        {
            _fileWriter?.Dispose();
            Directory.CreateDirectory(LogDirectory);

            string filePath = Path.Combine(LogDirectory, $"{logDate:yyyyMMdd}-{ReplicaId}.log");
            FileStream stream = new(filePath, FileMode.Append, FileAccess.Write, FileShare.Read);
            _fileWriter = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
            _currentLogDate = logDate;
        }

        _fileWriter.WriteLine(line);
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

    private void AppendScopes(StringBuilder builder)
    {
        bool hasScope = false;
        _scopeProvider.ForEachScope((scope, sb) => {
            if (!hasScope)
            {
                sb.Append(" | Scopes: ");
                hasScope = true;
            }
            else
                sb.Append(" => ");

            sb.Append(scope);
        }, builder);
    }

    private static void AppendStructuredState<TState>(StringBuilder builder, TState state)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> properties)
            return;

        bool hasProperty = false;
        foreach ((string key, object? value) in properties)
        {
            if (key is "{OriginalFormat}" or "newLine")
                continue;

            string formattedValue = (value?.ToString() ?? "null")
                .Replace("\r", "\\r", StringComparison.Ordinal)
                .Replace("\n", "\\n", StringComparison.Ordinal);

            builder.Append(hasProperty ? ", " : " | { ");
            builder.Append(key).Append('=').Append(formattedValue);
            hasProperty = true;
        }

        if (hasProperty)
            builder.Append(" }");
    }

    private static string FormatLogLevel(LogLevel logLevel) => logLevel switch {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "UNK"
    };
}