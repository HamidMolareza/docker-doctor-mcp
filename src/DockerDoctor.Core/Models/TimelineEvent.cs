using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// A single event in a stack timeline (post-MVP).
/// </summary>
public class TimelineEvent
{
    [JsonPropertyName("timestamp")]
    public DateTime Timestamp { get; init; }

    [JsonPropertyName("service")]
    public string Service { get; init; } = "";

    [JsonPropertyName("event_type")]
    public string EventType { get; init; } = "";

    [JsonPropertyName("detail")]
    public string? Detail { get; init; }
}
