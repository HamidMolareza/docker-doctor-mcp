using System.Globalization;
using System.Text.Json;
using Serilog.Events;
using Serilog.Formatting;

namespace DockerDoctor.Mcp.Logging;

internal sealed class SerilogLogEventFormatter : ITextFormatter
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public void Format(LogEvent logEvent, TextWriter output)
    {
        var payload = new
        {
            timestamp_utc = logEvent.Timestamp.UtcDateTime,
            level = logEvent.Level.ToString(),
            category = GetScalarString(logEvent, "SourceContext"),
            event_id = GetScalarInt(logEvent, "EventId_Id"),
            event_name = GetScalarString(logEvent, "EventId_Name"),
            message = logEvent.RenderMessage(CultureInfo.InvariantCulture),
            exception_type = logEvent.Exception?.GetType().FullName,
            exception_message = logEvent.Exception?.Message,
            stack_trace = logEvent.Exception?.StackTrace,
        };

        output.Write(JsonSerializer.Serialize(payload, SerializerOptions));
        output.WriteLine();
    }

    private static string? GetScalarString(LogEvent logEvent, string propertyName)
    {
        return logEvent.Properties.TryGetValue(propertyName, out var value)
            && value is ScalarValue scalar
            ? scalar.Value?.ToString()
            : null;
    }

    private static int? GetScalarInt(LogEvent logEvent, string propertyName)
    {
        if (logEvent.Properties.TryGetValue(propertyName, out var value)
            && value is ScalarValue scalar
            && scalar.Value is int intValue)
        {
            return intValue;
        }

        return null;
    }
}
