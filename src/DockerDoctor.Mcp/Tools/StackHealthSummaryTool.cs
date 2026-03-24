using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackHealthSummaryTool
{
    [McpServerTool(Name = "stack_health_summary"),
     Description("Returns aggregated health status for all services in a stack, including restart counts, exit codes, and detected issues.")]
    public async Task<DockerDoctorResponse<HealthSummary>> ExecuteAsync(
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        var data = await docker.GetHealthSummaryAsync(project, ct);
        return new DockerDoctorResponse<HealthSummary>
        {
            Tool = "stack_health_summary",
            Data = data,
        };
    }
}
