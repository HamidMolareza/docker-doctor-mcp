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
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = await docker.HttpProbeAsync(url, ct);
        stopwatch.Stop();

        return responses.Success(
            "stack_http_probe",
            result,
            stopwatch.ElapsedMilliseconds,
            evidence: result.Error is null ? [] : [$"Probe error: {result.Error}"],
            suggestions: ["Compare probe output with container health and proxy configuration."],
            rawEquivalentTokens: 150);
    }
}
