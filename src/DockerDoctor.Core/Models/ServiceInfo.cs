using System.Text.Json.Serialization;
using DockerDoctor.Core.Enums;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Information about a single service/container within a stack.
/// </summary>
public class ServiceInfo
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("container_id")]
    public string? ContainerId { get; init; }

    [JsonPropertyName("image")]
    public string Image { get; init; } = "";

    [JsonPropertyName("status")]
    public string Status { get; init; } = "";

    [JsonPropertyName("health")]
    public HealthStatus Health { get; init; } = HealthStatus.Unknown;

    [JsonPropertyName("ports")]
    public List<string> Ports { get; init; } = [];

    [JsonPropertyName("networks")]
    public List<string> Networks { get; init; } = [];

    [JsonPropertyName("restart_count")]
    public int RestartCount { get; init; }

    [JsonPropertyName("uptime")]
    public string? Uptime { get; init; }

    [JsonPropertyName("last_started")]
    public DateTimeOffset? LastStarted { get; init; }

    [JsonPropertyName("last_exit_code")]
    public int? LastExitCode { get; init; }

    [JsonPropertyName("depends_on")]
    public List<string> DependsOn { get; init; } = [];
}
