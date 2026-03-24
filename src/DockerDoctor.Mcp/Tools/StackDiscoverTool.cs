using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackDiscoverTool
{
    [McpServerTool(Name = "stack_discover"),
     Description("Discovers Docker Compose stacks and standalone containers. Returns project names, services, networks, and volumes.")]
    public async Task<DockerDoctorResponse<List<StackInfo>>> ExecuteAsync(
        IDockerAccessLayer docker,
        [Description("Optional project name filter")] string? project = null,
        CancellationToken ct = default)
    {
        var stacks = await docker.DiscoverStacksAsync(project, ct);
        return new DockerDoctorResponse<List<StackInfo>>
        {
            Tool = "stack_discover",
            Data = stacks,
        };
    }
}
