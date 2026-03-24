using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackDiscoverTool
{
    [McpServerTool(Name = "stack_discover"),
     Description("Discovers Docker Compose stacks and standalone containers. Returns project names, services, networks, and volumes.")]
    public async Task<DockerDoctorResponse<List<StackInfo>>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Optional project name filter")] string? project = null,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var stacks = await docker.DiscoverStacksAsync(project, ct);
        stopwatch.Stop();

        return responses.Success(
            "stack_discover",
            stacks,
            stopwatch.ElapsedMilliseconds,
            evidence: stacks.Select(stack => $"Discovered stack '{stack.ProjectName}' with {stack.Services.Count} service(s).").ToList(),
            suggestions: ["Use stack_health_summary on a project to inspect runtime health."],
            rawEquivalentTokens: 400);
    }
}
