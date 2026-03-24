using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackRecentErrorsTool
{
    [McpServerTool(Name = "stack_recent_errors"),
     Description("Extracts and clusters recent error lines from container logs. Returns error patterns with counts, timestamps, and sample lines.")]
    public async Task<DockerDoctorResponse<List<ErrorSummary>>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        [Description("Number of recent log lines to scan per service")] int tailLines = 200,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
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
        stopwatch.Stop();

        var ordered = results
            .OrderByDescending(result => result.TotalErrorLines)
            .ThenBy(result => result.Service, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return responses.Success(
            "stack_recent_errors",
            ordered,
            stopwatch.ElapsedMilliseconds,
            evidence: ordered.SelectMany(result => result.Clusters.Take(1).Select(cluster => $"{result.Service}: {cluster.Pattern} ({cluster.Count}x)")).ToList(),
            suggestions: ["Review stack_fix_suggestions for prioritized remediation ideas."],
            rawEquivalentTokens: 800);
    }
}
