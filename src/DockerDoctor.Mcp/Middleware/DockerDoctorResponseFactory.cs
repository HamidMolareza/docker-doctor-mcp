using System.Text.Json;
using System.Text.Json.Nodes;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Logging;

namespace DockerDoctor.Mcp.Middleware;

/// <summary>
/// Creates consistently redacted response envelopes with token metadata.
/// </summary>
public sealed class DockerDoctorResponseFactory
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly SecretRedactionMiddleware _redactionMiddleware;
    private readonly AuditLogWriter _auditLogWriter;

    public DockerDoctorResponseFactory(SecretRedactionMiddleware redactionMiddleware, AuditLogWriter auditLogWriter)
    {
        _redactionMiddleware = redactionMiddleware;
        _auditLogWriter = auditLogWriter;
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

        var response = DockerDoctorResponse<T>.CreateSuccess(
            tool,
            sanitizedData,
            sanitizedEvidence,
            sanitizedSuggestions,
            ResponseMetadata.FromPayload(sanitizedData, durationMs, rawEquivalentTokens));

        _auditLogWriter.WriteToolResponse(response);

        return response;
    }

    public DockerDoctorResponse<T> Failure<T>(
        string tool,
        string error,
        long durationMs,
        IReadOnlyCollection<string>? evidence = null,
        IReadOnlyCollection<string>? suggestions = null,
        int rawEquivalentTokens = 0)
    {
        var response = DockerDoctorResponse<T>.CreateFailure(
            tool,
            _redactionMiddleware.Process(error),
            SanitizeList(evidence),
            SanitizeList(suggestions),
            ResponseMetadata.FromPayload<object?>(null, durationMs, rawEquivalentTokens));

        _auditLogWriter.WriteToolResponse(response);

        return response;
    }

    private T Sanitize<T>(T value)
    {
        var node = JsonSerializer.SerializeToNode(value, SerializerOptions);
        if (node is null)
        {
            return value;
        }

        var sanitized = SanitizeNode(node);
        return sanitized.Deserialize<T>(SerializerOptions) ?? value;
    }

    private List<string> SanitizeList(IReadOnlyCollection<string>? values)
    {
        return values?.Select(_redactionMiddleware.Process).ToList() ?? [];
    }

    private JsonNode SanitizeNode(JsonNode node)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                var sanitizedObject = new JsonObject();
                foreach (var property in jsonObject.ToList())
                {
                    sanitizedObject[property.Key] = property.Value is null
                        ? null
                        : SanitizeNode(property.Value.DeepClone());
                }

                return sanitizedObject;

            case JsonArray jsonArray:
                var sanitizedArray = new JsonArray();
                foreach (var item in jsonArray)
                {
                    sanitizedArray.Add(item is null ? null : SanitizeNode(item.DeepClone()));
                }

                return sanitizedArray;

            case JsonValue jsonValue when jsonValue.TryGetValue<string>(out var stringValue):
                return JsonValue.Create(_redactionMiddleware.Process(stringValue))!;

            default:
                return node.DeepClone();
        }
    }
}
