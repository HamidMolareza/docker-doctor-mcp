using System.Text.Json.Serialization;

namespace DockerDoctor.Core.Models;

/// <summary>
/// Token-budget tracking metadata included in every response.
/// </summary>
public class ResponseMetadata
{
    [JsonPropertyName("estimated_tokens")]
    public int EstimatedTokens { get; init; }

    [JsonPropertyName("raw_equivalent_tokens")]
    public int RawEquivalentTokens { get; init; }

    [JsonPropertyName("token_savings_percent")]
    public double TokenSavingsPercent { get; init; }

    [JsonPropertyName("duration_ms")]
    public long DurationMs { get; init; }
}
