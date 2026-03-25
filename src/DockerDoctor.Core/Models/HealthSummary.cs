using System.Text.Json.Serialization;
using DockerDoctor.Core.Enums;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Aggregated health summary for a stack or set of containers.
/// </summary>
public class HealthSummary
{
    [JsonPropertyName("overall_status")]
    public HealthStatus OverallStatus { get; init; }

    [JsonPropertyName("services")]
    public List<ServiceHealthEntry> Services { get; init; } = [];

    [JsonPropertyName("issues")]
    public List<HealthIssue> Issues { get; init; } = [];

    [JsonPropertyName("suspected_failing_services")]
    public List<string> SuspectedFailingServices { get; init; } = [];

    [JsonPropertyName("top_health_blockers")]
    public List<string> TopHealthBlockers { get; init; } = [];
}

public class ServiceHealthEntry
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("running_state")]
    public string RunningState { get; init; } = "";

    [JsonPropertyName("status")]
    public HealthStatus Status { get; init; }

    [JsonPropertyName("classification")]
    public string Classification { get; init; } = "";

    [JsonPropertyName("restart_count")]
    public int RestartCount { get; init; }

    [JsonPropertyName("exit_code")]
    public int? ExitCode { get; init; }

    [JsonPropertyName("last_started")]
    public DateTime? LastStarted { get; init; }

    [JsonPropertyName("ports")]
    public List<string> Ports { get; init; } = [];
}

public class HealthIssue
{
    [JsonPropertyName("service")]
    public string Service { get; init; } = "";

    [JsonPropertyName("severity")]
    public Severity Severity { get; init; }

    [JsonPropertyName("message")]
    public string Message { get; init; } = "";
}
