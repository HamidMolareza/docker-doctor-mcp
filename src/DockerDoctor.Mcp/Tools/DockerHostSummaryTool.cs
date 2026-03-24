using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class DockerHostSummaryTool
{
    [McpServerTool(Name = "docker_host_summary"),
     Description("Returns a compact summary of the Docker host: version, OS, container counts, networks, and disk usage.")]
    public async Task<DockerDoctorResponse<HostSummary>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var data = await docker.GetHostSummaryAsync(ct);
        stopwatch.Stop();

        return responses.Success(
            "docker_host_summary",
            data,
            stopwatch.ElapsedMilliseconds,
            suggestions: ["Run stack discovery next to inspect active projects."],
            rawEquivalentTokens: 250);
    }
}
