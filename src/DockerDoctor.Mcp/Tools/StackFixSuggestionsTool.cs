using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackFixSuggestionsTool
{
    [McpServerTool(Name = "stack_fix_suggestions"),
     Description("Analyzes stack health, logs, and connectivity to produce prioritized, evidence-backed fix suggestions with remediation steps and safety levels.")]
    public async Task<DockerDoctorResponse<List<FixSuggestion>>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        IEnumerable<IDomainAdapter> adapters,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var suggestions = new List<FixSuggestion>();
        var services = await docker.GetServicesAsync(project, ct);
        var health = await docker.GetHealthSummaryAsync(project, ct);
        var connectivityFindings = await BuildConnectivityFindingsAsync(docker, services, ct);

        foreach (var issue in health.Issues
                     .Where(issue => issue.Severity >= Severity.Warning)
                     .DistinctBy(issue => $"{issue.Service}:{issue.Message}", StringComparer.OrdinalIgnoreCase))
        {
            suggestions.Add(new FixSuggestion
            {
                Service = issue.Service,
                Severity = issue.Severity,
                Category = issue.Severity >= Severity.Error ? "runtime_health" : "healthcheck",
                Summary = issue.Message,
                Confidence = "high",
                Evidence = [$"Service '{issue.Service}' reported: {issue.Message}"],
                RemediationSteps =
                [
                    $"Inspect recent logs for service '{issue.Service}'.",
                    $"Review restart and health behavior for '{issue.Service}'.",
                ],
                Safety = SafetyLevel.ReadOnly,
            });
        }

        foreach (var service in services.Where(service => service.ContainerId is not null))
        {
            var logs = await docker.GetContainerLogsAsync(service.ContainerId!, 120, ct);
            foreach (var cluster in ToolAnalysisHelpers.ClusterErrorLines(logs).Take(2))
            {
                suggestions.Add(new FixSuggestion
                {
                    Service = service.Name,
                    Severity = cluster.Severity,
                    Category = "log_pattern",
                    Summary = $"Recurring log pattern: {cluster.Pattern}",
                    Confidence = cluster.Count >= 3 ? "high" : "medium",
                    Evidence =
                    [
                        $"{cluster.Count} matching log lines detected for '{service.Name}'.",
                        cluster.SampleLine,
                    ],
                    RemediationSteps =
                    [
                        $"Review application logs for '{service.Name}'.",
                        "Correlate the repeated error with service startup dependencies.",
                    ],
                    Safety = SafetyLevel.ReadOnly,
                });
            }
        }

        foreach (var service in services)
        {
            foreach (var adapter in adapters.Where(adapter => adapter.CanHandle(service)))
            {
                var insight = await adapter.AnalyzeAsync(service, ct);
                if (insight.Findings.Count == 0)
                {
                    continue;
                }

                suggestions.Add(new FixSuggestion
                {
                    Service = service.Name,
                    Severity = Severity.Info,
                    Category = $"{adapter.Name}_heuristics",
                    Summary = insight.Summary,
                    Confidence = "medium",
                    Evidence = insight.Findings,
                    RemediationSteps = insight.Recommendations,
                    Safety = SafetyLevel.ReadOnly,
                });
            }
        }

        foreach (var finding in connectivityFindings)
        {
            suggestions.Add(new FixSuggestion
            {
                Service = finding.Service,
                Severity = finding.Severity,
                Category = finding.Rule,
                Summary = finding.Message,
                Confidence = finding.Severity >= Severity.Error ? "high" : "medium",
                Evidence = [finding.Message],
                RemediationSteps = string.IsNullOrWhiteSpace(finding.Remediation) ? [] : [finding.Remediation],
                Safety = SafetyLevel.ReadOnly,
            });
        }

        suggestions = suggestions
            .OrderByDescending(suggestion => suggestion.Severity)
            .ThenBy(suggestion => suggestion.Service, StringComparer.OrdinalIgnoreCase)
            .ThenBy(suggestion => suggestion.Category, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .Select((suggestion, index) => new FixSuggestion
            {
                Rank = index + 1,
                Service = suggestion.Service,
                Severity = suggestion.Severity,
                Category = suggestion.Category,
                Summary = suggestion.Summary,
                Confidence = suggestion.Confidence,
                Evidence = suggestion.Evidence,
                RemediationSteps = suggestion.RemediationSteps,
                Safety = suggestion.Safety,
            })
            .ToList();
        stopwatch.Stop();

        return responses.Success(
            "stack_fix_suggestions",
            suggestions,
            stopwatch.ElapsedMilliseconds,
            evidence: suggestions.Select(suggestion => suggestion.Summary).ToList(),
            suggestions: ["Use stack_recreate_component with dryRun=true before mutating a failing service."],
            rawEquivalentTokens: 700);
    }

    private static async Task<List<ValidationFinding>> BuildConnectivityFindingsAsync(
        IDockerAccessLayer docker,
        IReadOnlyCollection<ServiceInfo> services,
        CancellationToken ct)
    {
        var findings = new List<ValidationFinding>();

        foreach (var source in services.Where(service => !string.IsNullOrWhiteSpace(service.ContainerId)))
        {
            foreach (var dependency in source.DependsOn)
            {
                var target = services.FirstOrDefault(candidate => string.Equals(candidate.Name, dependency, StringComparison.OrdinalIgnoreCase));
                if (target is null)
                {
                    findings.Add(new ValidationFinding
                    {
                        Rule = "missing_dependency",
                        Severity = Severity.Error,
                        Service = source.Name,
                        Message = $"Dependency '{dependency}' is not present in the discovered stack.",
                        Remediation = "Verify compose dependency declarations.",
                    });
                    continue;
                }

                foreach (var port in ToolAnalysisHelpers.ExtractTargetPorts(target).Take(1))
                {
                    var connectivity = await docker.CheckConnectivityAsync(source.ContainerId!, target.Name, port, ct);
                    if (connectivity.Status != ConnectivityStatus.Reachable)
                    {
                        findings.Add(new ValidationFinding
                        {
                            Rule = "dependency_connectivity",
                            Severity = Severity.Error,
                            Service = source.Name,
                            Message = $"Dependency '{target.Name}:{port}' is not reachable ({connectivity.Status}).",
                            Remediation = "Check shared networks, target ports, and service startup order.",
                        });
                    }
                }
            }
        }

        return findings;
    }
}
