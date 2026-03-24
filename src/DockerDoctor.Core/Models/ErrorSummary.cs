using System.Text.Json.Serialization;
using DockerDoctor.Core.Enums;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Clustered/summarized recent errors from container logs.
/// </summary>
public class ErrorSummary
{
    [JsonPropertyName("service")]
    public string Service { get; init; } = "";

    [JsonPropertyName("total_error_lines")]
    public int TotalErrorLines { get; init; }

    [JsonPropertyName("clusters")]
    public List<ErrorCluster> Clusters { get; init; } = [];
}

public class ErrorCluster
{
    [JsonPropertyName("pattern")]
    public string Pattern { get; init; } = "";

    [JsonPropertyName("count")]
    public int Count { get; init; }

    [JsonPropertyName("severity")]
    public Severity Severity { get; init; }

    [JsonPropertyName("first_seen")]
    public DateTime? FirstSeen { get; init; }

    [JsonPropertyName("last_seen")]
    public DateTime? LastSeen { get; init; }

    [JsonPropertyName("sample_line")]
    public string SampleLine { get; init; } = "";
}
