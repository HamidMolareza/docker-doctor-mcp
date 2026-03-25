using Microsoft.Extensions.Logging;

namespace DockerDoctor.Mcp.Logging;

public sealed class ErrorFileLoggerProvider : ILoggerProvider
{
    private readonly string? _path;
    private readonly LogLevel _minimumLevel;

    public ErrorFileLoggerProvider(string? path, LogLevel minimumLevel = LogLevel.Warning)
    {
        _path = path;
        _minimumLevel = minimumLevel;
    }

    public ILogger CreateLogger(string categoryName) => new ErrorFileLogger(categoryName, _path, _minimumLevel);

    public void Dispose()
    {
    }

    private sealed class ErrorFileLogger : ILogger
    {
        private readonly string _categoryName;
        private readonly string? _path;
        private readonly LogLevel _minimumLevel;

        public ErrorFileLogger(string categoryName, string? path, LogLevel minimumLevel)
        {
            _categoryName = categoryName;
            _path = path;
            _minimumLevel = minimumLevel;
        }

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) =>
            !string.IsNullOrWhiteSpace(_path) && logLevel >= _minimumLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            JsonLineFileWriter.Append(
                _path,
                new
                {
                    timestamp_utc = DateTime.UtcNow,
                    level = logLevel.ToString(),
                    category = _categoryName,
                    event_id = eventId.Id,
                    event_name = eventId.Name,
                    message = formatter(state, exception),
                    exception_type = exception?.GetType().FullName,
                    exception_message = exception?.Message,
                    stack_trace = exception?.StackTrace,
                });
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
