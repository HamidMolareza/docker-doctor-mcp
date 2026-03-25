using System.Collections.Concurrent;
using System.Text.Json;
using Serilog;

namespace DockerDoctor.Mcp.Logging;

internal static class JsonLineFileWriter
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private static readonly ConcurrentDictionary<string, ILogger> Loggers = new(StringComparer.OrdinalIgnoreCase);

    public static void Append(string? path, object entry)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var serialized = JsonSerializer.Serialize(entry, SerializerOptions);
            var logger = Loggers.GetOrAdd(fullPath, CreateLogger);
            logger.Information("{Payload:l}", serialized);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[docker-doctor] Failed to write log file '{path}': {ex.Message}");
        }
    }

    private static ILogger CreateLogger(string path)
    {
        return new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(
                path,
                outputTemplate: "{Message:lj}{NewLine}",
                shared: true)
            .CreateLogger();
    }
}
