using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackHttpProbeTool
{
    [McpServerTool(Name = "stack_http_probe"),
     Description("Sends an HTTP request to a service endpoint and returns status code, response time, headers, and a body preview.")]
    public async Task<DockerDoctorResponse<HttpProbeResult>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Full URL to probe (e.g., http://localhost:8080/health)")] string url,
        [Description("Optional HTTP method. Defaults to GET.")] string method = "GET",
        [Description("Optional Host header override.")] string? hostHeader = null,
        [Description("Optional Origin header override.")] string? originHeader = null,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = await docker.HttpProbeAsync(url, method, hostHeader, originHeader, ct);
        stopwatch.Stop();

        return responses.Success(
            "stack_http_probe",
            result,
            stopwatch.ElapsedMilliseconds,
            evidence: BuildEvidence(result),
            suggestions: ["Compare probe output with container health and proxy configuration."],
            rawEquivalentTokens: 150);
    }

    private static IReadOnlyCollection<string> BuildEvidence(HttpProbeResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            return result.StatusCode.HasValue
                ? [$"Probe status: {result.Error}"]
                : [$"Probe failure: {result.Error}"];
        }

        return result.Interpretation is null ? [] : [$"Interpretation: {result.Interpretation}"];
    }
}
