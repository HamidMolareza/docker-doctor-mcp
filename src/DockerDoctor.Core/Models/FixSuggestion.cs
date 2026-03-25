using System.Text.Json.Serialization;
using DockerDoctor.Core.Enums;

namespace DockerDoctor.Core.Models;

/// <summary>
/// A prioritized fix suggestion with evidence and remediation steps.
/// </summary>
public class FixSuggestion
{
    [JsonPropertyName("rank")]
    public int Rank { get; init; }

    [JsonPropertyName("service")]
    public string? Service { get; init; }

    [JsonPropertyName("severity")]
    public Severity Severity { get; init; }

    [JsonPropertyName("category")]
    public string Category { get; init; } = "";

    [JsonPropertyName("summary")]
    public string Summary { get; init; } = "";

    [JsonPropertyName("confidence")]
    public string? Confidence { get; init; }

    [JsonPropertyName("evidence")]
    public List<string> Evidence { get; init; } = [];

    [JsonPropertyName("remediation_steps")]
    public List<string> RemediationSteps { get; init; } = [];

    [JsonPropertyName("safety")]
    public SafetyLevel Safety { get; init; }
}
