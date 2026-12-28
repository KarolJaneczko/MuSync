using Microsoft.Extensions.Logging;

namespace MuSync.Shared.Logging;

public sealed class AppLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private const LogLevel StoredLogLevel = LogLevel.Warning;

    private IExternalScopeProvider? _scopes;

    public event Action<string>? MessageLogged;
    public event Action<LogEntry>? EntryLogged;

    public ILogger CreateLogger(string categoryName) => new AppLogger(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
        MessageLogged = null;
        EntryLogged = null;
    }

    private void Write(LogLevel logLevel, string category, string message, Exception? exception)
    {
        message = WithPrefix(WithReason(message, exception));

        MessageLogged?.Invoke(message);

        if (logLevel >= StoredLogLevel)
        {
            EntryLogged?.Invoke(new LogEntry(DateTime.UtcNow, logLevel, category, message, exception));
        }
    }

    private static string WithReason(string message, Exception? exception)
    {
        var reason = exception is OperationCanceledException
            ? exception.Message
            : exception?.GetBaseException().Message;

        return string.IsNullOrWhiteSpace(reason) || message.Contains(reason, StringComparison.Ordinal)
            ? message
            : $"{message}: {reason}";
    }

    private string WithPrefix(string message)
    {
        _scopes?.ForEachScope((scope, _) => message = scope is string prefix ? $"[{prefix}] {message}" : message, 0);

        return message;
    }

    private sealed class AppLogger(AppLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            provider.Write(logLevel, category, formatter(state, exception), exception);
    }
}