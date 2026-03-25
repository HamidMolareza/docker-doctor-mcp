using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Compact summary of a Docker Compose configuration.
/// </summary>
public class ConfigSummary
{
    [JsonPropertyName("project_name")]
    public string ProjectName { get; init; } = "";

    [JsonPropertyName("services")]
    public List<ServiceConfigEntry> Services { get; init; } = [];

    [JsonPropertyName("warnings")]
    public List<string> Warnings { get; init; } = [];
}

public class ServiceConfigEntry
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("image")]
    public string Image { get; init; } = "";

    [JsonPropertyName("build_context")]
    public string? BuildContext { get; init; }

    [JsonPropertyName("restart_policy")]
    public string? RestartPolicy { get; init; }

    [JsonPropertyName("ports")]
    public List<string> Ports { get; init; } = [];

    [JsonPropertyName("environment_keys")]
    public List<string> EnvironmentKeys { get; init; } = [];

    [JsonPropertyName("volumes")]
    public List<string> Volumes { get; init; } = [];

    [JsonPropertyName("networks")]
    public List<string> Networks { get; init; } = [];

    [JsonPropertyName("depends_on")]
    public List<string> DependsOn { get; init; } = [];

    [JsonPropertyName("has_healthcheck")]
    public bool HasHealthcheck { get; init; }
}
