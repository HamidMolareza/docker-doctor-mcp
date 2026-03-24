using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class DockerHostSummaryTool
{
    [McpServerTool(Name = "docker_host_summary"),
     Description("Returns a compact summary of the Docker host: version, OS, container counts, networks, and disk usage.")]
    public async Task<DockerDoctorResponse<HostSummary>> ExecuteAsync(
        IDockerAccessLayer docker,
        CancellationToken ct)
    {
        var data = await docker.GetHostSummaryAsync(ct);
        return new DockerDoctorResponse<HostSummary>
        {
            Tool = "docker_host_summary",
            Data = data,
        };
    }
}
