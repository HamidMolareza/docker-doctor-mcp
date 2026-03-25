using System.Text.Json.Serialization;
using System.Text.Json;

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

    public static ResponseMetadata FromPayload<T>(T? payload, long durationMs, int rawEquivalentTokens = 0)
    {
        var estimatedTokens = EstimateTokens(payload);
        return new ResponseMetadata
        {
            EstimatedTokens = estimatedTokens,
            RawEquivalentTokens = rawEquivalentTokens,
            TokenSavingsPercent = rawEquivalentTokens <= 0
                ? 0
                : Math.Round(Math.Clamp((1 - (double)estimatedTokens / rawEquivalentTokens) * 100, 0, 100), 2),
            DurationMs = durationMs,
        };
    }

    private static int EstimateTokens<T>(T? payload)
    {
        if (payload is null)
        {
            return 0;
        }

        var json = JsonSerializer.Serialize(payload);
        return Math.Max(1, json.Length / 4);
    }
}
