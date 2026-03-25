using DockerDoctor.Core.Models;

namespace DockerDoctor.Mcp.Logging;

public sealed class AuditLogWriter
{
    private readonly DockerDoctorLogOptions _options;

    public AuditLogWriter(DockerDoctorLogOptions options)
    {
        _options = options;
    }

    public string? AuditLogPath => _options.AuditLogPath;

    public void WriteToolResponse<T>(DockerDoctorResponse<T> response)
    {
        if (_options.DebugMode)
        {
            JsonLineFileWriter.Append(
                _options.AuditLogPath,
                new
                {
                    timestamp_utc = DateTime.UtcNow,
                    event_type = "tool_response",
                    tool = response.Tool,
                    success = response.Success,
                    error = response.Error,
                    evidence_count = response.Evidence.Count,
                    suggestions_count = response.Suggestions.Count,
                    estimated_tokens = response.Metadata?.EstimatedTokens,
                    raw_equivalent_tokens = response.Metadata?.RawEquivalentTokens,
                    token_savings_percent = response.Metadata?.TokenSavingsPercent,
                    duration_ms = response.Metadata?.DurationMs,
                    debug_mode = true,
                    data = response.Data,
                    evidence = response.Evidence,
                    suggestions = response.Suggestions,
                    metadata = response.Metadata,
                    secrets_redacted = response.SecretsRedacted,
                });

            return;
        }

        JsonLineFileWriter.Append(
            _options.AuditLogPath,
            new
            {
                timestamp_utc = DateTime.UtcNow,
                event_type = "tool_response",
                tool = response.Tool,
                success = response.Success,
                error = response.Error,
                evidence_count = response.Evidence.Count,
                suggestions_count = response.Suggestions.Count,
                estimated_tokens = response.Metadata?.EstimatedTokens,
                raw_equivalent_tokens = response.Metadata?.RawEquivalentTokens,
                token_savings_percent = response.Metadata?.TokenSavingsPercent,
                duration_ms = response.Metadata?.DurationMs,
                debug_mode = false,
            });
    }

    public void WriteLifecycle(string eventType, object details)
    {
        JsonLineFileWriter.Append(
            _options.AuditLogPath,
            new
            {
                timestamp_utc = DateTime.UtcNow,
                event_type = eventType,
                details,
            });
    }
}
