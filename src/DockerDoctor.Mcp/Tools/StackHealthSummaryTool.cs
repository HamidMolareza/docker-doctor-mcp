using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackHealthSummaryTool
{
    [McpServerTool(Name = "stack_health_summary"),
     Description("Returns aggregated health status for all services in a stack, including restart counts, exit codes, and detected issues.")]
    public async Task<DockerDoctorResponse<HealthSummary>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var data = await docker.GetHealthSummaryAsync(project, ct);
        stopwatch.Stop();

        return responses.Success(
            "stack_health_summary",
            data,
            stopwatch.ElapsedMilliseconds,
            evidence: data.Issues.Select(issue => $"{issue.Service}: {issue.Message}").ToList(),
            suggestions: ["Inspect stack_recent_errors for failing services."],
            rawEquivalentTokens: 450);
    }
}
