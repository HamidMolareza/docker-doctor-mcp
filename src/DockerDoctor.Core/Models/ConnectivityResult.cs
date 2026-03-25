using System.Text.Json.Serialization;
using DockerDoctor.Core.Enums;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Results of connectivity checks between services.
/// </summary>
public class ConnectivityResult
{
    [JsonPropertyName("source_service")]
    public string SourceService { get; init; } = "";

    [JsonPropertyName("target_service")]
    public string TargetService { get; init; } = "";

    [JsonPropertyName("target_port")]
    public int TargetPort { get; init; }

    [JsonPropertyName("status")]
    public ConnectivityStatus Status { get; init; }

    [JsonPropertyName("resolves")]
    public bool? Resolves { get; init; }

    [JsonPropertyName("target_ip")]
    public string? TargetIp { get; init; }

    [JsonPropertyName("tcp_reachable")]
    public bool? TcpReachable { get; init; }

    [JsonPropertyName("likely_layer")]
    public string? LikelyLayer { get; init; }

    [JsonPropertyName("latency_ms")]
    public double? LatencyMs { get; init; }

    [JsonPropertyName("detail")]
    public string? Detail { get; init; }
}

/// <summary>
/// Full connectivity matrix for a stack.
/// </summary>
public class ConnectivityMatrix
{
    [JsonPropertyName("results")]
    public List<ConnectivityResult> Results { get; init; } = [];

    [JsonPropertyName("unreachable_pairs")]
    public int UnreachablePairs { get; init; }

    [JsonPropertyName("summary")]
    public string? Summary { get; init; }
}
