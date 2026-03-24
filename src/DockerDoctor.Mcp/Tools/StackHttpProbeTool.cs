using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackHttpProbeTool
{
    [McpServerTool(Name = "stack_http_probe"),
     Description("Sends an HTTP request to a service endpoint and returns status code, response time, headers, and a body preview.")]
    public async Task<DockerDoctorResponse<HttpProbeResult>> ExecuteAsync(
        IDockerAccessLayer docker,
        [Description("Full URL to probe (e.g., http://localhost:8080/health)")] string url,
        CancellationToken ct = default)
    {
        var result = await docker.HttpProbeAsync(url, ct);
        return new DockerDoctorResponse<HttpProbeResult>
        {
            Tool = "stack_http_probe",
            Data = result,
        };
    }
}
