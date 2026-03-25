using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Compact post-change verification result for a stack.
/// </summary>
public class SmokeTestResult
{
    [JsonPropertyName("project")]
    public string Project { get; init; } = "";

    [JsonPropertyName("status")]
    public string Status { get; init; } = "pass";

    [JsonPropertyName("summary")]
    public string Summary { get; init; } = "";

    [JsonPropertyName("checks")]
    public List<SmokeCheckResult> Checks { get; init; } = [];
}

public class SmokeCheckResult
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("target")]
    public string? Target { get; init; }

    [JsonPropertyName("status")]
    public string Status { get; init; } = "pass";

    [JsonPropertyName("detail")]
    public string Detail { get; init; } = "";
}
