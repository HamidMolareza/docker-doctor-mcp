using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Summary of the Docker host environment.
/// </summary>
public class HostSummary
{
    [JsonPropertyName("daemon_available")]
    public bool DaemonAvailable { get; init; } = true;

    [JsonPropertyName("docker_version")]
    public string DockerVersion { get; init; } = "";

    [JsonPropertyName("compose_version")]
    public string? ComposeVersion { get; init; }

    [JsonPropertyName("os")]
    public string Os { get; init; } = "";

    [JsonPropertyName("architecture")]
    public string Architecture { get; init; } = "";

    [JsonPropertyName("total_containers")]
    public int TotalContainers { get; init; }

    [JsonPropertyName("running_containers")]
    public int RunningContainers { get; init; }

    [JsonPropertyName("stopped_containers")]
    public int StoppedContainers { get; init; }

    [JsonPropertyName("restarting_containers")]
    public int RestartingContainers { get; init; }

    [JsonPropertyName("total_images")]
    public int TotalImages { get; init; }

    [JsonPropertyName("network_count")]
    public int NetworkCount { get; init; }

    [JsonPropertyName("volume_count")]
    public int VolumeCount { get; init; }

    [JsonPropertyName("networks")]
    public List<string> Networks { get; init; } = [];

    [JsonPropertyName("disk_usage_summary")]
    public string? DiskUsageSummary { get; init; }
}
