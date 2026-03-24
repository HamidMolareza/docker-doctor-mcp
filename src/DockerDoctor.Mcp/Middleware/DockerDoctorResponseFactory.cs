using System.Text.Json;
using DockerDoctor.Core.Models;

namespace DockerDoctor.Mcp.Middleware;

/// <summary>
/// Creates consistently redacted response envelopes with token metadata.
/// </summary>
public sealed class DockerDoctorResponseFactory
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly SecretRedactionMiddleware _redactionMiddleware;

    public DockerDoctorResponseFactory(SecretRedactionMiddleware redactionMiddleware)
    {
        _redactionMiddleware = redactionMiddleware;
    }

    public DockerDoctorResponse<T> Success<T>(
        string tool,
        T data,
        long durationMs,
        IReadOnlyCollection<string>? evidence = null,
        IReadOnlyCollection<string>? suggestions = null,
        int rawEquivalentTokens = 0)
    {
        var sanitizedData = Sanitize(data);
        var sanitizedEvidence = SanitizeList(evidence);
        var sanitizedSuggestions = SanitizeList(suggestions);

        return DockerDoctorResponse<T>.CreateSuccess(
            tool,
            sanitizedData,
            sanitizedEvidence,
            sanitizedSuggestions,
            ResponseMetadata.FromPayload(sanitizedData, durationMs, rawEquivalentTokens));
    }

    public DockerDoctorResponse<T> Failure<T>(
        string tool,
        string error,
        long durationMs,
        IReadOnlyCollection<string>? evidence = null,
        IReadOnlyCollection<string>? suggestions = null,
        int rawEquivalentTokens = 0)
    {
        return DockerDoctorResponse<T>.CreateFailure(
            tool,
            _redactionMiddleware.Process(error),
            SanitizeList(evidence),
            SanitizeList(suggestions),
            ResponseMetadata.FromPayload<object?>(null, durationMs, rawEquivalentTokens));
    }

    private T Sanitize<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, SerializerOptions);
        var redactedJson = _redactionMiddleware.Process(json);
        return JsonSerializer.Deserialize<T>(redactedJson, SerializerOptions) ?? value;
    }

    private List<string> SanitizeList(IReadOnlyCollection<string>? values)
    {
        return values?.Select(_redactionMiddleware.Process).ToList() ?? [];
    }
}
