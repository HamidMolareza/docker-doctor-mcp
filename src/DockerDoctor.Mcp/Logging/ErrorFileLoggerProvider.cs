using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;
using Serilog.Events;

namespace DockerDoctor.Mcp.Logging;

public sealed class ErrorFileLoggerProvider : ILoggerProvider
{
    private readonly SerilogLoggerProvider _innerProvider;

    public ErrorFileLoggerProvider(string? path, LogLevel minimumLevel = LogLevel.Warning)
    {
        var logger = CreateLogger(path, minimumLevel);
        _innerProvider = new SerilogLoggerProvider(logger, dispose: true);
    }

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => _innerProvider.CreateLogger(categoryName);

    public void Dispose()
    {
        _innerProvider.Dispose();
    }

    private static Serilog.ILogger CreateLogger(string? path, LogLevel minimumLevel)
    {
        var configuration = new LoggerConfiguration()
            .MinimumLevel.Is(ToSerilogLevel(minimumLevel));

        if (!string.IsNullOrWhiteSpace(path))
        {
            configuration = configuration.WriteTo.File(
                new SerilogLogEventFormatter(),
                path,
                restrictedToMinimumLevel: ToSerilogLevel(minimumLevel),
                shared: true);
        }

        return configuration.CreateLogger();
    }

    private static LogEventLevel ToSerilogLevel(LogLevel level)
    {
        return level switch
        {
            LogLevel.Trace => LogEventLevel.Verbose,
            LogLevel.Debug => LogEventLevel.Debug,
            LogLevel.Information => LogEventLevel.Information,
            LogLevel.Warning => LogEventLevel.Warning,
            LogLevel.Error => LogEventLevel.Error,
            LogLevel.Critical => LogEventLevel.Fatal,
            _ => LogEventLevel.Information,
        };
    }
}
