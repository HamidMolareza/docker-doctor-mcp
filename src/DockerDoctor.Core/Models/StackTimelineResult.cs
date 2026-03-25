using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Compact timeline summary for recent stack events.
/// </summary>
public class StackTimelineResult
{
    [JsonPropertyName("project")]
    public string Project { get; init; } = "";

    [JsonPropertyName("event_count")]
    public int EventCount { get; init; }

    [JsonPropertyName("summary")]
    public string Summary { get; init; } = "";

    [JsonPropertyName("events")]
    public List<TimelineEvent> Events { get; init; } = [];
}
