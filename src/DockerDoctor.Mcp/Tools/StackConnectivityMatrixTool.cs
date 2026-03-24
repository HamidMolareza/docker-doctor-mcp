using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackConnectivityMatrixTool
{
    [McpServerTool(Name = "stack_connectivity_matrix"),
     Description("Tests DNS and TCP connectivity between all service pairs in a stack. Differentiates DNS failure, TCP refused, TCP timeout, and reachable.")]
    public async Task<DockerDoctorResponse<ConnectivityMatrix>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var services = await docker.GetServicesAsync(project, ct);
        var results = new List<ConnectivityResult>();

        foreach (var source in services.Where(service => !string.IsNullOrWhiteSpace(service.ContainerId)))
        {
            var targets = services
                .Where(target => !string.Equals(target.Name, source.Name, StringComparison.OrdinalIgnoreCase))
                .Where(target => source.DependsOn.Count == 0
                    || source.DependsOn.Contains(target.Name, StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (targets.Count == 0)
            {
                targets = services
                    .Where(target => !string.Equals(target.Name, source.Name, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            foreach (var target in targets)
            {
                foreach (var targetPort in ToolAnalysisHelpers.ExtractTargetPorts(target).Take(2))
                {
                    var result = await docker.CheckConnectivityAsync(source.ContainerId!, target.Name, targetPort, ct);
                    results.Add(result);
                }
            }
        }

        var unreachablePairs = results.Count(result => result.Status != DockerDoctor.Core.Enums.ConnectivityStatus.Reachable);
        var matrix = new ConnectivityMatrix
        {
            Results = results
                .OrderBy(result => result.SourceService, StringComparer.OrdinalIgnoreCase)
                .ThenBy(result => result.TargetService, StringComparer.OrdinalIgnoreCase)
                .ThenBy(result => result.TargetPort)
                .ToList(),
            UnreachablePairs = unreachablePairs,
            Summary = results.Count == 0
                ? "No service-to-service connectivity checks could be derived."
                : $"Checked {results.Count} service-port path(s); {unreachablePairs} were unreachable.",
        };
        stopwatch.Stop();

        return responses.Success(
            "stack_connectivity_matrix",
            matrix,
            stopwatch.ElapsedMilliseconds,
            evidence: matrix.Results
                .Where(result => result.Status != DockerDoctor.Core.Enums.ConnectivityStatus.Reachable)
                .Select(result => $"{result.SourceService}->{result.TargetService}:{result.TargetPort} {result.Status}")
                .ToList(),
            suggestions: ["Investigate DNS failures before TCP issues when both appear."],
            rawEquivalentTokens: 650);
    }
}
