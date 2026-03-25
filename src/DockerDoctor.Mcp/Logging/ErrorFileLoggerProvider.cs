using Microsoft.Extensions.Logging;

namespace DockerDoctor.Mcp.Logging;

public sealed class ErrorFileLoggerProvider : ILoggerProvider
{
    private readonly string? _path;

    public ErrorFileLoggerProvider(string? path)
    {
        _path = path;
    }

    public ILogger CreateLogger(string categoryName) => new ErrorFileLogger(categoryName, _path);

    public void Dispose()
    {
    }

    private sealed class ErrorFileLogger : ILogger
    {
        private readonly string _categoryName;
        private readonly string? _path;

        public ErrorFileLogger(string categoryName, string? path)
        {
            _categoryName = categoryName;
            _path = path;
        }

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) =>
            !string.IsNullOrWhiteSpace(_path) && logLevel >= LogLevel.Warning;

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
