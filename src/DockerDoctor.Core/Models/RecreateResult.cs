using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Result of a service recreate/restart operation.
/// </summary>
public class RecreateResult
{
    [JsonPropertyName("service")]
    public string Service { get; init; } = "";

    [JsonPropertyName("dry_run")]
    public bool DryRun { get; init; }

    [JsonPropertyName("actions_taken")]
    public List<string> ActionsTaken { get; init; } = [];

    [JsonPropertyName("previous_status")]
    public string? PreviousStatus { get; init; }

    [JsonPropertyName("new_status")]
    public string? NewStatus { get; init; }

    [JsonPropertyName("validation_summary")]
    public string? ValidationSummary { get; init; }

    [JsonPropertyName("duration_ms")]
    public long DurationMs { get; init; }
}
