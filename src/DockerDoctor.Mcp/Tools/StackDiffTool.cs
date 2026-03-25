using System.ComponentModel;
using System.Diagnostics;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Infrastructure.Docker;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackDiffTool
{
    [McpServerTool(Name = "stack_diff"),
     Description("Compares running stack state against compose-file expectations and highlights drift in services, images, ports, networks, dependencies, and healthchecks.")]
    public async Task<DockerDoctorResponse<StackDiffResult>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        ComposeFileParser parser,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var stacks = await docker.DiscoverStacksAsync(project, ct);
        var stack = stacks.FirstOrDefault(candidate => string.Equals(candidate.ProjectName, project, StringComparison.OrdinalIgnoreCase));
        var runtimeServices = await docker.GetServicesAsync(project, ct);
        var composeFiles = stack?.ComposeFiles
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];

        var findings = new List<StackDiffFinding>();
        if (composeFiles.Count == 0)
        {
            findings.Add(new StackDiffFinding
            {
                Rule = "compose_files_missing",
                Severity = Severity.Warning,
                Message = "No compose files were discoverable for this project; runtime drift is compared with limited context.",
                Remediation = "Ensure the stack was started with Docker Compose labels or provide compose file metadata.",
            });
        }

        var configuredServices = MergeConfiguredServices(parser, composeFiles, findings);
        AddPresenceFindings(configuredServices, runtimeServices, findings);
        AddSharedServiceFindings(configuredServices, runtimeServices, findings);

        var orderedFindings = findings
            .OrderByDescending(finding => finding.Severity)
            .ThenBy(finding => finding.Service, StringComparer.OrdinalIgnoreCase)
            .ThenBy(finding => finding.Rule, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var result = new StackDiffResult
        {
            Project = project,
            ComposeFiles = composeFiles,
            DriftDetected = orderedFindings.Any(finding => finding.Rule != "compose_files_missing"),
            Summary = BuildSummary(project, composeFiles.Count, orderedFindings),
            Findings = orderedFindings,
        };

        stopwatch.Stop();
        return responses.Success(
            "stack_diff",
            result,
            stopwatch.ElapsedMilliseconds,
            evidence: orderedFindings.Select(finding => finding.Message).ToList(),
            suggestions: ["Use stack_validate after fixing drift to verify the runtime state is healthy."],
            rawEquivalentTokens: 420);
    }

    private static Dictionary<string, ServiceConfigEntry> MergeConfiguredServices(
        ComposeFileParser parser,
        IReadOnlyCollection<string> composeFiles,
        ICollection<StackDiffFinding> findings)
    {
        var merged = new Dictionary<string, ServiceConfigEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var composeFile in composeFiles)
        {
            if (!File.Exists(composeFile))
            {
                findings.Add(new StackDiffFinding
                {
                    Rule = "compose_file_missing",
                    Severity = Severity.Warning,
                    Message = $"Compose file '{composeFile}' is missing on disk.",
                    Expected = composeFile,
                    Remediation = "Restore the compose file or update stack metadata to point at the correct location.",
                });
                continue;
            }

            foreach (var service in parser.Parse(composeFile))
            {
                merged[service.Key] = MergeServiceEntry(merged.TryGetValue(service.Key, out var current) ? current : null, service.Key, service.Value);
            }
        }

        return merged;
    }

    private static ServiceConfigEntry MergeServiceEntry(ServiceConfigEntry? current, string serviceName, ComposeServiceDefinition definition)
    {
        return new ServiceConfigEntry
        {
            Name = serviceName,
            Image = definition.Image ?? current?.Image ?? string.Empty,
            BuildContext = definition.Build ?? current?.BuildContext,
            RestartPolicy = definition.Restart ?? current?.RestartPolicy,
            Ports = definition.Ports ?? current?.Ports ?? [],
            EnvironmentKeys = definition.Environment?.Keys
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                .ToList() ?? current?.EnvironmentKeys ?? [],
            Volumes = definition.Volumes ?? current?.Volumes ?? [],
            Networks = definition.Networks ?? current?.Networks ?? [],
            DependsOn = definition.DependsOn ?? current?.DependsOn ?? [],
            HasHealthcheck = definition.Healthcheck is not null || current?.HasHealthcheck == true,
        };
    }

    private static void AddPresenceFindings(
        IReadOnlyDictionary<string, ServiceConfigEntry> configuredServices,
        IReadOnlyCollection<ServiceInfo> runtimeServices,
        ICollection<StackDiffFinding> findings)
    {
        foreach (var configured in configuredServices.Keys
                     .Where(name => runtimeServices.All(service => !string.Equals(service.Name, name, StringComparison.OrdinalIgnoreCase)))
                     .OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            findings.Add(new StackDiffFinding
            {
                Rule = "missing_in_runtime",
                Severity = Severity.Error,
                Service = configured,
                Message = $"Configured service '{configured}' is missing from the running stack.",
                Expected = "running service",
                Actual = "not discovered",
                Remediation = "Start the missing service or remove it from the compose project if it is no longer expected.",
            });
        }

        foreach (var runtime in runtimeServices
                     .Where(service => !configuredServices.ContainsKey(service.Name))
                     .Select(service => service.Name)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            findings.Add(new StackDiffFinding
            {
                Rule = "unexpected_runtime_service",
                Severity = Severity.Warning,
                Service = runtime,
                Message = $"Runtime service '{runtime}' is not defined in the discovered compose files.",
                Expected = "service defined in compose",
                Actual = "runtime-only service",
                Remediation = "Check for stale containers, override compose files, or manual docker run usage.",
            });
        }
    }

    private static void AddSharedServiceFindings(
        IReadOnlyDictionary<string, ServiceConfigEntry> configuredServices,
        IReadOnlyCollection<ServiceInfo> runtimeServices,
        ICollection<StackDiffFinding> findings)
    {
        foreach (var runtime in runtimeServices)
        {
            if (!configuredServices.TryGetValue(runtime.Name, out var configured))
            {
                continue;
            }

            AddMismatchFinding(
                configured.Name,
                configured.Image,
                runtime.Image,
                "image_drift",
                "Image reference differs between compose and runtime.",
                "Recreate the service with the expected image or update the compose file to match the deployed version.",
                findings);

            AddSetMismatchFinding(
                configured.Name,
                ToolAnalysisHelpers.ExtractConfiguredTargetPorts(configured),
                ToolAnalysisHelpers.ExtractTargetPorts(runtime),
                "target_port_drift",
                "Container target ports differ between compose and runtime.",
                "Review service port mappings and recreate the container if the published target ports drifted.",
                findings);

            AddSetMismatchFinding(
                configured.Name,
                ToolAnalysisHelpers.ExtractConfiguredPublishedPorts(configured),
                ToolAnalysisHelpers.ExtractPublishedPorts(runtime),
                "published_port_drift",
                "Published host ports differ between compose and runtime.",
                "Review host port mappings and clean up stale containers or overrides.",
                findings);

            AddSetMismatchFinding(
                configured.Name,
                configured.Networks,
                runtime.Networks,
                "network_drift",
                "Attached networks differ between compose and runtime.",
                "Reconnect the service to the expected networks or update the compose network declarations.",
                findings);

            AddSetMismatchFinding(
                configured.Name,
                configured.DependsOn,
                runtime.DependsOn,
                "dependency_drift",
                "Declared dependencies differ between compose and runtime metadata.",
                "Check compose depends_on declarations and redeploy the service metadata if needed.",
                findings);

            if (configured.HasHealthcheck && runtime.Health == HealthStatus.NoHealthcheck)
            {
                findings.Add(new StackDiffFinding
                {
                    Rule = "healthcheck_missing_runtime",
                    Severity = Severity.Warning,
                    Service = configured.Name,
                    Message = $"Service '{configured.Name}' declares a healthcheck in compose but runtime metadata reports none.",
                    Expected = "healthcheck configured",
                    Actual = "no healthcheck detected",
                    Remediation = "Recreate the service so the healthcheck definition is applied.",
                });
            }
        }
    }

    private static void AddMismatchFinding(
        string service,
        string? expected,
        string? actual,
        string rule,
        string message,
        string remediation,
        ICollection<StackDiffFinding> findings)
    {
        if (string.Equals(expected ?? string.Empty, actual ?? string.Empty, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        findings.Add(new StackDiffFinding
        {
            Rule = rule,
            Severity = Severity.Warning,
            Service = service,
            Message = message,
            Expected = expected,
            Actual = actual,
            Remediation = remediation,
        });
    }

    private static void AddSetMismatchFinding<T>(
        string service,
        IReadOnlyCollection<T> expected,
        IReadOnlyCollection<T> actual,
        string rule,
        string message,
        string remediation,
        ICollection<StackDiffFinding> findings)
    {
        var expectedOrdered = expected
            .Select(value => value?.ToString())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var actualOrdered = actual
            .Select(value => value?.ToString())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (expectedOrdered.SequenceEqual(actualOrdered, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        findings.Add(new StackDiffFinding
        {
            Rule = rule,
            Severity = Severity.Warning,
            Service = service,
            Message = message,
            Expected = expectedOrdered.Count == 0 ? "<none>" : string.Join(", ", expectedOrdered),
            Actual = actualOrdered.Count == 0 ? "<none>" : string.Join(", ", actualOrdered),
            Remediation = remediation,
        });
    }

    private static string BuildSummary(string project, int composeFileCount, IReadOnlyCollection<StackDiffFinding> findings)
    {
        if (findings.Count == 0)
        {
            return $"No runtime drift detected for '{project}' across {composeFileCount} compose file(s).";
        }

        var blockingCount = findings.Count(finding => finding.Severity >= Severity.Error);
        var warningCount = findings.Count - blockingCount;
        return $"{findings.Count} drift finding(s) detected for '{project}' ({blockingCount} error, {warningCount} warning).";
    }
}
