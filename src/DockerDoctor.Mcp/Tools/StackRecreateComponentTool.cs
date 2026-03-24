using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackRecreateComponentTool
{
    [McpServerTool(Name = "stack_recreate_component"),
     Description("Safely recreates a single service in a stack (stop, remove, recreate). Supports dry-run mode to preview actions without executing.")]
    public async Task<DockerDoctorResponse<RecreateResult>> ExecuteAsync(
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        [Description("Service name to recreate")] string service,
        [Description("Preview actions without executing")] bool dryRun = false,
        CancellationToken ct = default)
    {
        var result = await docker.RecreateServiceAsync(project, service, dryRun, ct);
        return new DockerDoctorResponse<RecreateResult>
        {
            Tool = "stack_recreate_component",
            Data = result,
        };
    }
}
