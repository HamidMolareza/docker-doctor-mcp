using System.Collections.Concurrent;
using System.Text.Json;

namespace DockerDoctor.Mcp.Logging;

internal static class JsonLineFileWriter
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private static readonly ConcurrentDictionary<string, object> Locks = new(StringComparer.OrdinalIgnoreCase);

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
            var fileLock = Locks.GetOrAdd(fullPath, _ => new object());

            lock (fileLock)
            {
                File.AppendAllText(fullPath, serialized + Environment.NewLine);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[docker-doctor] Failed to write log file '{path}': {ex.Message}");
        }
    }
}
