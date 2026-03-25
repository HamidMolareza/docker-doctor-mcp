using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackValidateTool
{
    [McpServerTool(Name = "stack_validate"),
     Description("Runs validation rules against a stack: missing healthchecks, port conflicts, network misconfigurations, missing dependencies, and common anti-patterns.")]
    public async Task<DockerDoctorResponse<ValidationResult>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var services = await docker.GetServicesAsync(project, ct);
        var findings = new List<ValidationFinding>();

        foreach (var service in services)
        {
            if (service.Health is DockerDoctor.Core.Enums.HealthStatus.Unhealthy
                or DockerDoctor.Core.Enums.HealthStatus.Exited
                or DockerDoctor.Core.Enums.HealthStatus.Restarting)
            {
                findings.Add(new ValidationFinding
                {
                    Rule = "service_health",
                    Severity = DockerDoctor.Core.Enums.Severity.Error,
                    Service = service.Name,
                    Message = $"Service is in a failing state: {service.Health}.",
                    Remediation = "Inspect logs and fix the underlying startup or healthcheck issue.",
                });
            }
            else if (service.Health == DockerDoctor.Core.Enums.HealthStatus.NoHealthcheck)
            {
                findings.Add(new ValidationFinding
                {
                    Rule = "missing_healthcheck",
                    Severity = DockerDoctor.Core.Enums.Severity.Warning,
                    Service = service.Name,
                    Message = "Service has no healthcheck configured.",
                    Remediation = "Add a lightweight readiness probe for safer rollout validation.",
                });
            }

            if (service.Networks.Count == 0)
            {
                findings.Add(new ValidationFinding
                {
                    Rule = "missing_network",
                    Severity = DockerDoctor.Core.Enums.Severity.Warning,
                    Service = service.Name,
                    Message = "Service is not attached to any Docker network.",
                    Remediation = "Attach the service to the expected compose network.",
                });
            }

            foreach (var dependency in service.DependsOn
                         .Where(dependency => services.All(candidate => !string.Equals(candidate.Name, dependency, StringComparison.OrdinalIgnoreCase))))
            {
                findings.Add(new ValidationFinding
                {
                    Rule = "missing_dependency",
                    Severity = DockerDoctor.Core.Enums.Severity.Error,
                    Service = service.Name,
                    Message = $"Dependency '{dependency}' is not present in the discovered stack.",
                    Remediation = "Verify compose service names and dependency declarations.",
                });
            }

            if (service.ContainerId is not null)
            {
                var logs = await docker.GetContainerLogsAsync(service.ContainerId, 80, ct);
                foreach (var cluster in ToolAnalysisHelpers.ClusterErrorLines(logs).Take(1))
                {
                    if (ToolAnalysisHelpers.IsLikelyHttpService(service)
                        && ToolAnalysisHelpers.IsLoopbackOriginMismatch(cluster))
                    {
                        continue;
                    }

                    findings.Add(new ValidationFinding
                    {
                        Rule = "recent_errors",
                        Severity = cluster.Severity,
                        Service = service.Name,
                        Message = $"Recent error pattern detected: {cluster.Pattern}",
                        Remediation = "Inspect recent container logs before retrying the service.",
                    });
                }
            }
        }

        var duplicatedPorts = services
            .SelectMany(service => ToolAnalysisHelpers.ExtractPublishedPorts(service).Select(port => (service.Name, port)))
            .GroupBy(entry => entry.port)
            .Where(group => group.Count() > 1);

        foreach (var duplicatedPort in duplicatedPorts)
        {
            findings.Add(new ValidationFinding
            {
                Rule = "port_conflict",
                Severity = DockerDoctor.Core.Enums.Severity.Warning,
                Message = $"Published port {duplicatedPort.Key} is claimed by multiple services.",
                Remediation = "Adjust host port mappings to avoid collisions.",
            });
        }

        foreach (var source in services.Where(service => !string.IsNullOrWhiteSpace(service.ContainerId)))
        {
            foreach (var dependency in source.DependsOn)
            {
                var target = services.FirstOrDefault(candidate => string.Equals(candidate.Name, dependency, StringComparison.OrdinalIgnoreCase));
                if (target is null)
                {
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
                            Remediation = "Verify shared networks, service names, and exposed ports.",
                        });
                    }
                }
            }
        }

        foreach (var service in services.Where(ToolAnalysisHelpers.IsLikelyHttpService))
        {
            foreach (var port in ToolAnalysisHelpers.ExtractLikelyHttpPorts(service).Take(1))
            {
                var probe = await docker.HttpProbeAsync($"http://localhost:{port}/", ct: ct);
                if (probe is null)
                {
                    findings.Add(new ValidationFinding
                    {
                        Rule = "http_probe",
                        Severity = Severity.Warning,
                        Service = service.Name,
                        Message = $"HTTP probe on port {port} did not return a result.",
                        Remediation = "Confirm the service is bound to the expected published port and path.",
                    });
                }
                else if (probe.Error is not null)
                {
                    findings.Add(new ValidationFinding
                    {
                        Rule = "http_probe",
                        Severity = Severity.Warning,
                        Service = service.Name,
                        Message = $"HTTP probe on port {port} failed: {probe.Error}",
                        Remediation = "Confirm the service is bound to the expected published port and path.",
                    });
                }
                else if (probe.StatusCode is >= 500)
                {
                    findings.Add(new ValidationFinding
                    {
                        Rule = "http_probe",
                        Severity = Severity.Error,
                        Service = service.Name,
                        Message = $"HTTP probe on port {port} returned {probe.StatusCode}.",
                        Remediation = "Review application logs or upstream dependencies causing server errors.",
                    });
                }
            }
        }

        var hasBlockingIssues = findings.Any(finding => finding.Severity >= DockerDoctor.Core.Enums.Severity.Error);
        var result = new ValidationResult
        {
            Valid = !hasBlockingIssues,
            Summary = ToolAnalysisHelpers.BuildValidationSummary(findings.Count, !hasBlockingIssues),
            Findings = findings
                .OrderByDescending(finding => finding.Severity)
                .ThenBy(finding => finding.Service, StringComparer.OrdinalIgnoreCase)
                .ThenBy(finding => finding.Rule, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
        stopwatch.Stop();

        return responses.Success(
            "stack_validate",
            result,
            stopwatch.ElapsedMilliseconds,
            evidence: result.Findings.Select(finding => finding.Message).ToList(),
            suggestions: ["Resolve blocking validation findings before restarting dependent services."],
            rawEquivalentTokens: 500);
    }
}
