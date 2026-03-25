using System.Diagnostics;
using System.ComponentModel;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using DockerDoctor.Infrastructure.Docker;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackConfigSummaryTool
{
    [McpServerTool(Name = "stack_config_summary"),
     Description("Parses docker-compose.yml and returns a compact config summary: services, images, ports, env keys, volumes, networks, and healthchecks.")]
    public Task<DockerDoctorResponse<ConfigSummary>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        ComposeFileParser parser,
        [Description("Path to docker-compose.yml file")] string composeFile,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var parsedServices = parser.Parse(composeFile);
        var warnings = new List<string>();

        if (parsedServices.Count == 0)
        {
            warnings.Add("No services were found in the compose file.");
        }

        var summary = new ConfigSummary
        {
            ProjectName = Path.GetFileName(Path.GetDirectoryName(composeFile) ?? composeFile),
            Services = parsedServices
                .Select(service => new ServiceConfigEntry
                {
                    Name = service.Key,
                    Image = service.Value.Image ?? string.Empty,
                    BuildContext = service.Value.Build,
                    RestartPolicy = service.Value.Restart,
                    Ports = service.Value.Ports ?? [],
                    EnvironmentKeys = service.Value.Environment?.Keys
                        .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                        .ToList() ?? [],
                    Volumes = service.Value.Volumes ?? [],
                    Networks = service.Value.Networks?.Count > 0
                        ? service.Value.Networks
                        : string.IsNullOrWhiteSpace(service.Value.NetworkMode)
                            ? []
                            : [service.Value.NetworkMode],
                    DependsOn = service.Value.DependsOn ?? [],
                    HasHealthcheck = service.Value.Healthcheck is not null,
                })
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Warnings = warnings,
        };
        stopwatch.Stop();

        return Task.FromResult(responses.Success(
            "stack_config_summary",
            summary,
            stopwatch.ElapsedMilliseconds,
            evidence: warnings,
            suggestions: ["Run stack_validate or stack_fix_suggestions after reviewing config."],
            rawEquivalentTokens: 350));
    }
}
