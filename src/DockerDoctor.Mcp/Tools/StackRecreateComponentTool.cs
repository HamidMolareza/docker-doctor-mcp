using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackRecreateComponentTool
{
    [McpServerTool(Name = "stack_recreate_component"),
     Description("Safely recreates a single service in a stack (stop, remove, recreate). Supports dry-run mode to preview actions without executing.")]
    public async Task<DockerDoctorResponse<RecreateResult>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        [Description("Service name to recreate")] string service,
        [Description("Preview actions without executing")] bool dryRun = false,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = await docker.RecreateServiceAsync(project, service, dryRun, ct);
        stopwatch.Stop();

        return responses.Success(
            "stack_recreate_component",
            result,
            stopwatch.ElapsedMilliseconds,
            evidence: result.ActionsTaken,
            suggestions: ["Run stack_health_summary after a real recreate to confirm recovery."],
            rawEquivalentTokens: 250);
    }
}
