using System.Text.Json.Serialization;
using DockerDoctor.Core.Enums;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Summarizes drift between compose configuration intent and runtime state.
/// </summary>
public class StackDiffResult
{
    [JsonPropertyName("project")]
    public string Project { get; init; } = "";

    [JsonPropertyName("compose_files")]
    public List<string> ComposeFiles { get; init; } = [];

    [JsonPropertyName("drift_detected")]
    public bool DriftDetected { get; init; }

    [JsonPropertyName("summary")]
    public string Summary { get; init; } = "";

    [JsonPropertyName("normalization_notes")]
    public List<string> NormalizationNotes { get; init; } = [];

    [JsonPropertyName("findings")]
    public List<StackDiffFinding> Findings { get; init; } = [];
}

public class StackDiffFinding
{
    [JsonPropertyName("rule")]
    public string Rule { get; init; } = "";

    [JsonPropertyName("severity")]
    public Severity Severity { get; init; }

    [JsonPropertyName("service")]
    public string? Service { get; init; }

    [JsonPropertyName("message")]
    public string Message { get; init; } = "";

    [JsonPropertyName("expected")]
    public string? Expected { get; init; }

    [JsonPropertyName("actual")]
    public string? Actual { get; init; }

    [JsonPropertyName("remediation")]
    public string? Remediation { get; init; }
}
