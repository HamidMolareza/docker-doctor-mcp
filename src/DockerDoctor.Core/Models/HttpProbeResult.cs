using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Result of an HTTP probe against a service endpoint.
/// </summary>
public class HttpProbeResult
{
    [JsonPropertyName("service")]
    public string Service { get; init; } = "";

    [JsonPropertyName("method")]
    public string Method { get; init; } = "GET";

    [JsonPropertyName("url")]
    public string Url { get; init; } = "";

    [JsonPropertyName("host_header")]
    public string? HostHeader { get; init; }

    [JsonPropertyName("origin_header")]
    public string? OriginHeader { get; init; }

    [JsonPropertyName("status_code")]
    public int? StatusCode { get; init; }

    [JsonPropertyName("response_time_ms")]
    public double? ResponseTimeMs { get; init; }

    [JsonPropertyName("body_preview")]
    public string? BodyPreview { get; init; }

    [JsonPropertyName("headers")]
    public Dictionary<string, string>? Headers { get; init; }

    [JsonPropertyName("request_headers")]
    public Dictionary<string, string>? RequestHeaders { get; init; }

    [JsonPropertyName("error")]
    public string? Error { get; init; }

    [JsonPropertyName("tls_valid")]
    public bool? TlsValid { get; init; }

    [JsonPropertyName("interpretation")]
    public string? Interpretation { get; init; }
}
