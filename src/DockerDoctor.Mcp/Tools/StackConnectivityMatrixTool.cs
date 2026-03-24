using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackConnectivityMatrixTool
{
    [McpServerTool(Name = "stack_connectivity_matrix"),
     Description("Tests DNS and TCP connectivity between all service pairs in a stack. Differentiates DNS failure, TCP refused, TCP timeout, and reachable.")]
    public async Task<DockerDoctorResponse<ConnectivityMatrix>> ExecuteAsync(
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        // TODO: Build pairs from services and depends_on, run connectivity checks
        var services = await docker.GetServicesAsync(project, ct);
        var matrix = new ConnectivityMatrix();

        return new DockerDoctorResponse<ConnectivityMatrix>
        {
            Tool = "stack_connectivity_matrix",
            Data = matrix,
        };
    }
}
