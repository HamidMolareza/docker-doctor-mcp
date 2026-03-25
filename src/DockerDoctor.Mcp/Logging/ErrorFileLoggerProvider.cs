using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;
using Serilog.Events;

namespace DockerDoctor.Mcp.Logging;

public sealed class ErrorFileLoggerProvider : ILoggerProvider
{
    private readonly SerilogLoggerProvider _innerProvider;

    public ErrorFileLoggerProvider(string? path)
    {
        var logger = CreateSerilogLogger(path);
        _innerProvider = new SerilogLoggerProvider(logger, dispose: true);
    }

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => _innerProvider.CreateLogger(categoryName);

    public void Dispose()
    {
        _innerProvider.Dispose();
    }

    private static Serilog.ILogger CreateSerilogLogger(string? path)
    {
        var configuration = new LoggerConfiguration()
            .MinimumLevel.Error();

        if (!string.IsNullOrWhiteSpace(path))
        {
            configuration = configuration.WriteTo.File(
                new SerilogLogEventFormatter(),
                path,
                restrictedToMinimumLevel: LogEventLevel.Error,
                shared: true);
        }

        return configuration.CreateLogger();
    }
}
