using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackRecentErrorsTool
{
    [McpServerTool(Name = "stack_recent_errors"),
     Description("Extracts and clusters recent error lines from container logs. Returns error patterns with counts, timestamps, and sample lines.")]
    public async Task<DockerDoctorResponse<List<ErrorSummary>>> ExecuteAsync(
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        [Description("Number of recent log lines to scan per service")] int tailLines = 200,
        CancellationToken ct = default)
    {
        var services = await docker.GetServicesAsync(project, ct);
        var results = new List<ErrorSummary>();

        foreach (var svc in services)
        {
            if (svc.ContainerId is null) continue;
            var logs = await docker.GetContainerLogsAsync(svc.ContainerId, tailLines, ct);
            var clusters = ToolAnalysisHelpers.ClusterErrorLines(logs);

            if (clusters.Count == 0)
            {
                continue;
            }

            results.Add(new ErrorSummary
            {
                Service = svc.Name,
                TotalErrorLines = clusters.Sum(cluster => cluster.Count),
                Clusters = clusters,
            });
        }

        return new DockerDoctorResponse<List<ErrorSummary>>
        {
            Tool = "stack_recent_errors",
            Data = results
                .OrderByDescending(result => result.TotalErrorLines)
                .ThenBy(result => result.Service, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }
}
