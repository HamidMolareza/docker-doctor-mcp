using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Base response envelope for all Docker Doctor MCP tool results.
/// Every tool response inherits this to give agents a predictable shape.
/// </summary>
public class DockerDoctorResponse<T>
{
    [JsonPropertyName("schema_version")]
    public string SchemaVersion { get; init; } = "1.0";

    [JsonPropertyName("tool")]
    public required string Tool { get; init; }

    [JsonPropertyName("success")]
    public bool Success { get; init; } = true;

    [JsonPropertyName("error")]
    public string? Error { get; init; }

    [JsonPropertyName("data")]
    public T? Data { get; init; }

    [JsonPropertyName("evidence")]
    public List<string> Evidence { get; init; } = [];

    [JsonPropertyName("suggestions")]
    public List<string> Suggestions { get; init; } = [];

    [JsonPropertyName("secrets_redacted")]
    public bool SecretsRedacted { get; init; } = true;

    [JsonPropertyName("metadata")]
    public ResponseMetadata? Metadata { get; init; }

    public static DockerDoctorResponse<T> CreateSuccess(
        string tool,
        T data,
        IReadOnlyCollection<string>? evidence = null,
        IReadOnlyCollection<string>? suggestions = null,
        ResponseMetadata? metadata = null)
    {
        return new DockerDoctorResponse<T>
        {
            Tool = tool,
            Data = data,
            Evidence = evidence?.ToList() ?? [],
            Suggestions = suggestions?.ToList() ?? [],
            Metadata = metadata,
        };
    }

    public static DockerDoctorResponse<T> CreateFailure(
        string tool,
        string error,
        IReadOnlyCollection<string>? evidence = null,
        IReadOnlyCollection<string>? suggestions = null,
        ResponseMetadata? metadata = null)
    {
        return new DockerDoctorResponse<T>
        {
            Tool = tool,
            Success = false,
            Error = error,
            Evidence = evidence?.ToList() ?? [],
            Suggestions = suggestions?.ToList() ?? [],
            Metadata = metadata,
        };
    }
}
