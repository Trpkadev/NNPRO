using System.Collections.Concurrent;

namespace Backend.Extensions;

[ProviderAlias("ELearning")]
public sealed class ELearningLoggerProvider(LogLevel minLevel = LogLevel.Information) : ILoggerProvider, ISupportExternalScope {
    private readonly ConcurrentDictionary<string, Logger> _loggers = new(StringComparer.Ordinal);
    private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new Logger(name, minLevel, _scopeProvider));

    public void Dispose() => _loggers.Clear();

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopeProvider = scopeProvider;
}