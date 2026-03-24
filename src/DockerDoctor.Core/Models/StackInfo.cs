using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Discovered Docker Compose stack with its services.
/// </summary>
public class StackInfo
{
    [JsonPropertyName("project_name")]
    public string ProjectName { get; init; } = "";

    [JsonPropertyName("compose_file")]
    public string? ComposeFile { get; init; }

    [JsonPropertyName("compose_files")]
    public List<string> ComposeFiles { get; init; } = [];

    [JsonPropertyName("working_dir")]
    public string? WorkingDir { get; init; }

    [JsonPropertyName("env_files")]
    public List<string> EnvFiles { get; init; } = [];

    [JsonPropertyName("bind_mounts")]
    public List<string> BindMounts { get; init; } = [];

    [JsonPropertyName("services")]
    public List<ServiceInfo> Services { get; init; } = [];

    [JsonPropertyName("networks")]
    public List<string> Networks { get; init; } = [];

    [JsonPropertyName("volumes")]
    public List<string> Volumes { get; init; } = [];

    [JsonPropertyName("standalone")]
    public bool Standalone { get; init; }
}
