using System.ComponentModel;
using System.Diagnostics;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackSmokeTestTool
{
    [McpServerTool(Name = "stack_smoke_test"),
     Description("Runs a compact post-change smoke test for a stack using health, dependency connectivity, and lightweight HTTP reachability checks.")]
    public async Task<DockerDoctorResponse<SmokeTestResult>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var services = await docker.GetServicesAsync(project, ct);
        var checks = new List<SmokeCheckResult>();

        if (services.Count == 0)
        {
            checks.Add(new SmokeCheckResult
            {
                Name = "service_inventory",
                Status = "fail",
                Detail = "No services were discovered for the requested project.",
            });
        }
        else
        {
            var health = await docker.GetHealthSummaryAsync(project, ct);
            checks.Add(BuildHealthCheck(health));
            var validationFindings = await BuildValidationFindingsAsync(docker, services, ct);
            checks.Add(BuildValidationCheck(validationFindings));

            foreach (var service in services.Where(service => !string.IsNullOrWhiteSpace(service.ContainerId)))
            {
                foreach (var dependency in service.DependsOn)
                {
                    var target = services.FirstOrDefault(candidate => string.Equals(candidate.Name, dependency, StringComparison.OrdinalIgnoreCase));
                    if (target is null)
                    {
                        checks.Add(new SmokeCheckResult
                        {
                            Name = "dependency_presence",
                            Target = $"{service.Name}->{dependency}",
                            Status = "fail",
                            Detail = $"Declared dependency '{dependency}' was not discovered in the running stack.",
                        });
                        continue;
                    }

                    foreach (var port in ToolAnalysisHelpers.ExtractTargetPorts(target).Take(1))
                    {
                        var connectivity = await docker.CheckConnectivityAsync(service.ContainerId!, target.Name, port, ct);
                        checks.Add(new SmokeCheckResult
                        {
                            Name = "dependency_connectivity",
                            Target = $"{service.Name}->{target.Name}:{port}",
                            Status = connectivity.Status == ConnectivityStatus.Reachable ? "pass" : "fail",
                            Detail = connectivity.Status == ConnectivityStatus.Reachable
                                ? $"Dependency reachable with {connectivity.Status}."
                                : $"Dependency probe failed with {connectivity.Status}: {connectivity.Detail}",
                        });
                    }
                }
            }

            foreach (var service in services.Where(ToolAnalysisHelpers.IsLikelyHttpService))
            {
                var preferredPorts = ToolAnalysisHelpers.ExtractPublishedPorts(service);
                var candidatePorts = preferredPorts.Count > 0
                    ? preferredPorts
                    : ToolAnalysisHelpers.ExtractLikelyHttpPorts(service);

                foreach (var port in candidatePorts.Take(1))
                {
                    var probe = await docker.HttpProbeAsync($"http://localhost:{port}/", ct: ct);
                    checks.Add(new SmokeCheckResult
                    {
                        Name = "http_probe",
                        Target = $"{service.Name}:{port}",
                        Status = DetermineHttpStatus(probe),
                        Detail = probe?.Error
                            ?? probe?.Interpretation
                            ?? (probe?.StatusCode.HasValue == true
                                ? $"HTTP {probe.StatusCode.Value}."
                                : "Probe did not return a response payload."),
                    });
                }
            }
        }

        var result = new SmokeTestResult
        {
            Project = project,
            Status = DetermineOverallStatus(checks),
            Summary = BuildSummary(checks),
            Checks = checks,
        };

        stopwatch.Stop();
        return responses.Success(
            "stack_smoke_test",
            result,
            stopwatch.ElapsedMilliseconds,
            evidence: checks.Select(check => $"{check.Name}: {check.Status}").ToList(),
            suggestions: ["Follow up with stack_validate or stack_fix_suggestions if the smoke test is degraded or failing."],
            rawEquivalentTokens: 380);
    }

    private static SmokeCheckResult BuildHealthCheck(HealthSummary health)
    {
        var status = health.OverallStatus switch
        {
            HealthStatus.Healthy when health.Issues.Count == 0 => "pass",
            HealthStatus.Healthy => "degraded",
            HealthStatus.Starting or HealthStatus.NoHealthcheck or HealthStatus.Unknown => "degraded",
            _ => "fail",
        };

        var blockers = health.TopHealthBlockers.Count == 0
            ? "No health blockers reported."
            : string.Join(" | ", health.TopHealthBlockers);

        return new SmokeCheckResult
        {
            Name = "stack_health",
            Status = status,
            Detail = blockers,
        };
    }

    private static SmokeCheckResult BuildValidationCheck(IReadOnlyCollection<ValidationFinding> findings)
    {
        var blockingCount = findings.Count(finding => finding.Severity >= Severity.Error);
        var warningCount = findings.Count(finding => finding.Severity == Severity.Warning || finding.Severity == Severity.Info);

        var status = blockingCount > 0
            ? "fail"
            : warningCount > 0
                ? "degraded"
                : "pass";

        var detail = findings.Count == 0
            ? "No validation findings derived during smoke verification."
            : $"{findings.Count} derived validation finding(s): {blockingCount} blocking, {warningCount} advisory.";

        return new SmokeCheckResult
        {
            Name = "validation",
            Status = status,
            Detail = detail,
        };
    }

    private static async Task<List<ValidationFinding>> BuildValidationFindingsAsync(
        IDockerAccessLayer docker,
        IReadOnlyCollection<ServiceInfo> services,
        CancellationToken ct)
    {
        var findings = new List<ValidationFinding>();

        foreach (var service in services)
        {
            if (service.Health == HealthStatus.NoHealthcheck)
            {
                findings.Add(new ValidationFinding
                {
                    Rule = "missing_healthcheck",
                    Severity = Severity.Warning,
                    Service = service.Name,
                    Message = "Service has no healthcheck configured.",
                    Remediation = "Add a lightweight readiness probe for safer rollout validation.",
                });
            }

            if (service.Health is HealthStatus.Unhealthy or HealthStatus.Exited or HealthStatus.Restarting)
            {
                findings.Add(new ValidationFinding
                {
                    Rule = "service_health",
                    Severity = Severity.Error,
                    Service = service.Name,
                    Message = $"Service is in a failing state: {service.Health}.",
                    Remediation = "Inspect logs and fix the startup or health issue before rollout validation.",
                });
            }

            if (service.ContainerId is not null)
            {
                var logs = await docker.GetContainerLogsAsync(service.ContainerId, 120, ct) ?? [];
                var topCluster = ToolAnalysisHelpers.ClusterErrorLines(logs).FirstOrDefault();
                if (topCluster is not null)
                {
                    if (ToolAnalysisHelpers.IsLikelyHttpService(service)
                        && ToolAnalysisHelpers.IsLoopbackOriginMismatch(topCluster))
                    {
                        continue;
                    }

                    findings.Add(new ValidationFinding
                    {
                        Rule = "recent_errors",
                        Severity = topCluster.Severity,
                        Service = service.Name,
                        Message = $"Recent repeated error pattern detected ({topCluster.Count}x): {topCluster.Pattern}",
                        Remediation = "Inspect recent container logs before treating the service as healthy.",
                    });
                }
            }
        }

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
                        Remediation = "Verify compose service names and dependency declarations.",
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
                            Remediation = "Verify shared networks, service names, and exposed ports.",
                        });
                    }
                }
            }
        }

        return findings
            .DistinctBy(finding => $"{finding.Rule}:{finding.Service}:{finding.Message}", StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string DetermineOverallStatus(IReadOnlyCollection<SmokeCheckResult> checks)
    {
        if (checks.Any(check => string.Equals(check.Status, "fail", StringComparison.OrdinalIgnoreCase)))
        {
            return "fail";
        }

        if (checks.Any(check => string.Equals(check.Status, "degraded", StringComparison.OrdinalIgnoreCase)))
        {
            return "degraded";
        }

        return "pass";
    }

    private static string DetermineHttpStatus(HttpProbeResult? probe)
    {
        if (probe is null)
        {
            return "fail";
        }

        if (!string.IsNullOrWhiteSpace(probe.Error))
        {
            return probe.StatusCode is >= 300 and < 500 ? "degraded" : "fail";
        }

        return probe.StatusCode is >= 500 ? "fail" : "pass";
    }

    private static string BuildSummary(IReadOnlyCollection<SmokeCheckResult> checks)
    {
        if (checks.Count == 0)
        {
            return "No smoke-test checks were run.";
        }

        var grouped = checks
            .GroupBy(check => check.Status, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .Select(group => $"{group.Key}: {group.Count()}")
            .ToList();

        return $"Smoke test completed with {checks.Count} check(s): {string.Join(", ", grouped)}.";
    }
}
