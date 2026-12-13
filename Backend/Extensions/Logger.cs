using System.Globalization;
using System.Text;

namespace Backend.Extensions;

public sealed class Logger(string categoryName, string replicaId, TimeProvider timeProvider, ELearningLoggerProvider provider) : ILogger {
    public IDisposable BeginScope<TState>(TState state) where TState : notnull => provider.ScopeProvider.Push(state);

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
            return;

        ArgumentNullException.ThrowIfNull(formatter);

        string message = formatter(state, exception).Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

        if (string.IsNullOrEmpty(message) && exception is null)
            return;

        var nowUtc = timeProvider.GetUtcNow();

        StringBuilder builder = new();
        builder.Append(nowUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
            .Append(" [")
            .Append(FormatLogLevel(logLevel))
            .Append("] [")
            .Append(replicaId)
            .Append("] ");

        if (eventId.Id != 0)
            builder.Append('(').Append(eventId.Id).Append(") ");

        builder.Append(categoryName)
            .Append(": ")
            .Append(message);

        AppendScopes(builder);
        AppendStructuredState(builder, state);

        if (exception is not null)
            builder.Append(" | Exception: ").Append(Sanitize(exception.ToString()));

        string formattedLine = builder.ToString();
        provider.EnqueueFileLog(DateOnly.FromDateTime(nowUtc.UtcDateTime), logLevel, eventId.Id, formattedLine);
    }

    private static string Sanitize(string value) => value.ReplaceLineEndings("\\n");

    private void AppendScopes(StringBuilder builder)
    {
        bool hasScope = false;
        provider.ScopeProvider.ForEachScope((scope, sb) => {
            if (!hasScope)
            {
                sb.Append(" | Scopes: ");
                hasScope = true;
            }
            else
                sb.Append(" => ");

            string formattedScope = (scope?.ToString() ?? "null")
                .Replace("\r", "\\r", StringComparison.Ordinal)
                .Replace("\n", "\\n", StringComparison.Ordinal);

            sb.Append(formattedScope);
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