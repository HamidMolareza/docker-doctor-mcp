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
        var validationFindings = await BuildValidationFindingsAsync(docker, services, ct);

        foreach (var issue in health.Issues
                     .Where(issue => issue.Severity >= Severity.Warning
                         || issue.Message.Contains("healthcheck", StringComparison.OrdinalIgnoreCase))
                     .DistinctBy(issue => $"{issue.Service}:{issue.Message}", StringComparer.OrdinalIgnoreCase))
        {
            suggestions.Add(new FixSuggestion
            {
                Service = issue.Service,
                Severity = issue.Severity == Severity.Info ? Severity.Warning : issue.Severity,
                Category = issue.Message.Contains("healthcheck", StringComparison.OrdinalIgnoreCase) ? "missing_healthcheck" : "runtime_health",
                Summary = issue.Message,
                Confidence = "high",
                Evidence = [$"Service '{issue.Service}' reported: {issue.Message}"],
                RemediationSteps =
                [
                    issue.Message.Contains("healthcheck", StringComparison.OrdinalIgnoreCase)
                        ? $"Add a readiness/healthcheck for '{issue.Service}' so future diagnostics and smoke tests can verify it."
                        : $"Inspect recent logs for service '{issue.Service}'.",
                    $"Review restart and health behavior for '{issue.Service}'.",
                ],
                Safety = SafetyLevel.ReadOnly,
            });
        }

        foreach (var finding in validationFindings)
        {
            suggestions.Add(CreateSuggestionFromValidationFinding(finding));
        }

        foreach (var service in services.Where(service => service.ContainerId is not null))
        {
            var logs = await docker.GetContainerLogsAsync(service.ContainerId!, 120, ct) ?? [];
            foreach (var cluster in ToolAnalysisHelpers.ClusterErrorLines(logs).Take(2))
            {
                if (ToolAnalysisHelpers.IsLikelyHttpService(service)
                    && ToolAnalysisHelpers.IsLoopbackOriginMismatch(cluster))
                {
                    continue;
                }

                suggestions.Add(new FixSuggestion
                {
                    Service = service.Name,
                    Severity = cluster.Severity,
                    Category = cluster.Pattern.Contains("timeout", StringComparison.OrdinalIgnoreCase)
                        ? "recurring_timeout"
                        : "log_pattern",
                    Summary = cluster.Pattern.Contains("timeout", StringComparison.OrdinalIgnoreCase)
                        ? $"Recurring timeout pattern detected: {cluster.Pattern}"
                        : $"Recurring log pattern: {cluster.Pattern}",
                    Confidence = cluster.Count >= 3 ? "high" : "medium",
                    Evidence =
                    [
                        $"{cluster.Count} matching log lines detected for '{service.Name}'.",
                        cluster.SampleLine,
                    ],
                    RemediationSteps =
                    [
                        cluster.Pattern.Contains("timeout", StringComparison.OrdinalIgnoreCase)
                            ? $"Review DNS/upstream connectivity for '{service.Name}' and verify the target service or upstream can respond in time."
                            : $"Review application logs for '{service.Name}'.",
                        "Correlate the repeated error with service startup dependencies and recent config changes.",
                    ],
                    Safety = SafetyLevel.ReadOnly,
                });
            }
        }

        foreach (var probeSuggestion in await BuildHttpProbeSuggestionsAsync(docker, services, ct))
        {
            suggestions.Add(probeSuggestion);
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

        suggestions = suggestions
            .DistinctBy(suggestion => $"{suggestion.Service}:{suggestion.Category}:{suggestion.Summary}", StringComparer.OrdinalIgnoreCase)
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

    private static async Task<List<ValidationFinding>> BuildValidationFindingsAsync(
        IDockerAccessLayer docker,
        IReadOnlyCollection<ServiceInfo> services,
        CancellationToken ct)
    {
        var findings = new List<ValidationFinding>();

        foreach (var source in services.Where(service => !string.IsNullOrWhiteSpace(service.ContainerId)))
        {
            if (source.Health == HealthStatus.NoHealthcheck)
            {
                findings.Add(new ValidationFinding
                {
                    Rule = "missing_healthcheck",
                    Severity = Severity.Warning,
                    Service = source.Name,
                    Message = "Service has no healthcheck configured.",
                    Remediation = "Add a lightweight readiness probe for safer rollout validation.",
                });
            }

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

        foreach (var source in services.Where(service => !string.IsNullOrWhiteSpace(service.ContainerId)))
        {
            var logs = await docker.GetContainerLogsAsync(source.ContainerId!, 120, ct) ?? [];
            var topCluster = ToolAnalysisHelpers.ClusterErrorLines(logs).FirstOrDefault();
            if (topCluster is not null)
            {
                if (ToolAnalysisHelpers.IsLikelyHttpService(source)
                    && ToolAnalysisHelpers.IsLoopbackOriginMismatch(topCluster))
                {
                    continue;
                }

                findings.Add(new ValidationFinding
                {
                    Rule = "recent_errors",
                    Severity = topCluster.Severity,
                    Service = source.Name,
                    Message = $"Recent repeated error pattern detected ({topCluster.Count}x): {topCluster.Pattern}",
                    Remediation = "Inspect recent logs before declaring the service healthy.",
                });
            }
        }

        return findings
            .DistinctBy(finding => $"{finding.Rule}:{finding.Service}:{finding.Message}", StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<List<FixSuggestion>> BuildHttpProbeSuggestionsAsync(
        IDockerAccessLayer docker,
        IReadOnlyCollection<ServiceInfo> services,
        CancellationToken ct)
    {
        var suggestions = new List<FixSuggestion>();

        foreach (var service in services.Where(service => ToolAnalysisHelpers.ExtractPublishedPorts(service).Count > 0
            || ToolAnalysisHelpers.IsLikelyHttpService(service)))
        {
            var ports = ToolAnalysisHelpers.ExtractPublishedPorts(service);
            if (ports.Count == 0)
            {
                continue;
            }

            var probe = await docker.HttpProbeAsync($"http://localhost:{ports[0]}/", ct: ct);
            if (probe is null)
            {
                continue;
            }

            var indicatesOriginIssue =
                (probe.Interpretation?.Contains("Origin", StringComparison.OrdinalIgnoreCase) ?? false)
                || (probe.Interpretation?.Contains("base URL", StringComparison.OrdinalIgnoreCase) ?? false)
                || (probe.BodyPreview?.Contains("Invalid origin", StringComparison.OrdinalIgnoreCase) ?? false);

            if (!indicatesOriginIssue)
            {
                continue;
            }

            suggestions.Add(new FixSuggestion
            {
                Service = service.Name,
                Severity = Severity.Warning,
                Category = "origin_base_url",
                Summary = "HTTP probe suggests an origin or base-URL mismatch.",
                Confidence = "medium",
                Evidence =
                [
                    probe.Error ?? $"HTTP {probe.StatusCode}",
                    probe.Interpretation ?? "Probe matched origin/base URL heuristics.",
                ],
                RemediationSteps =
                [
                    "Verify the application's base URL or APP_BASE_URL matches the public URL clients use.",
                    "If a reverse proxy is involved, re-check forwarded Host/Origin behavior and any allow-list configuration.",
                ],
                Safety = SafetyLevel.ReadOnly,
            });
        }

        return suggestions;
    }

    private static FixSuggestion CreateSuggestionFromValidationFinding(ValidationFinding finding)
    {
        var category = finding.Rule switch
        {
            "missing_healthcheck" => "missing_healthcheck",
            "dependency_connectivity" => "dependency_connectivity",
            "missing_dependency" => "missing_dependency",
            "recent_errors" when finding.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase) => "recurring_timeout",
            _ => finding.Rule,
        };

        return new FixSuggestion
        {
            Service = finding.Service,
            Severity = finding.Severity == Severity.Info ? Severity.Warning : finding.Severity,
            Category = category,
            Summary = finding.Message,
            Confidence = finding.Severity >= Severity.Error ? "high" : "medium",
            Evidence = [finding.Message],
            RemediationSteps = string.IsNullOrWhiteSpace(finding.Remediation) ? [] : [finding.Remediation],
            Safety = SafetyLevel.ReadOnly,
        };
    }
}
