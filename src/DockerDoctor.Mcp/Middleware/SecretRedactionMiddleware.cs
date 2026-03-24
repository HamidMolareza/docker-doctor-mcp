using System.Text.Json;
using DockerDoctor.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace DockerDoctor.Mcp.Middleware;

/// <summary>
/// Post-processing middleware that applies secret redaction to all tool responses
/// before they are returned to the MCP client.
/// </summary>
public class SecretRedactionMiddleware
{
    private readonly ISecretRedactor _redactor;
    private readonly ILogger<SecretRedactionMiddleware> _logger;

    public SecretRedactionMiddleware(ISecretRedactor redactor, ILogger<SecretRedactionMiddleware> logger)
    {
        _redactor = redactor;
        _logger = logger;
    }

    /// <summary>
    /// Redacts secrets from a serialized JSON response string.
    /// </summary>
    public string Process(string jsonResponse)
    {
        try
        {
            return _redactor.Redact(jsonResponse);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Secret redaction failed; returning original response");
            return jsonResponse;
        }
    }
}
