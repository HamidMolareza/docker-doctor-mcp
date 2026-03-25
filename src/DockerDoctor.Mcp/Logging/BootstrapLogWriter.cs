namespace DockerDoctor.Mcp.Logging;

public sealed class BootstrapLogWriter
{
    private readonly DockerDoctorLogOptions _options;

    public BootstrapLogWriter(DockerDoctorLogOptions options)
    {
        _options = options;
    }

    public void WriteLifecycle(string phase, object? details = null)
    {
        var entry = new
        {
            timestamp_utc = DateTime.UtcNow,
            event_type = "startup_lifecycle",
            phase,
            pid = Environment.ProcessId,
            debug_mode = _options.DebugMode,
            details,
        };

        JsonLineFileWriter.Append(_options.AuditLogPath, entry);
    }

    public void WriteFailure(string phase, Exception exception, object? details = null)
    {
        var detailSummary = details is null ? null : details.ToString();
        var entry = new
        {
            timestamp_utc = DateTime.UtcNow,
            event_type = "startup_failure",
            phase,
            pid = Environment.ProcessId,
            debug_mode = _options.DebugMode,
            details,
            summary = $"Startup failure during '{phase}'. {exception.GetType().Name}: {exception.Message}",
            detail = detailSummary,
            exception_type = exception.GetType().FullName,
            exception_message = exception.Message,
            stack_trace = exception.StackTrace,
        };

        JsonLineFileWriter.Append(_options.ErrorLogPath, entry);
        JsonLineFileWriter.Append(_options.AuditLogPath, entry);
        Console.Error.WriteLine($"[docker-doctor] startup failure during {phase}: {exception.Message}");
    }
}
