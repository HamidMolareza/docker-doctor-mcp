using System.ComponentModel;
using DockerDoctor.Core.Models;
using DockerDoctor.Infrastructure.Docker;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackConfigSummaryTool
{
    [McpServerTool(Name = "stack_config_summary"),
     Description("Parses docker-compose.yml and returns a compact config summary: services, images, ports, env keys, volumes, networks, and healthchecks.")]
    public Task<DockerDoctorResponse<ConfigSummary>> ExecuteAsync(
        ComposeFileParser parser,
        [Description("Path to docker-compose.yml file")] string composeFile,
        CancellationToken ct = default)
    {
        // TODO: Parse compose file and build summary
        var summary = new ConfigSummary { ProjectName = Path.GetDirectoryName(composeFile) ?? "" };

        return Task.FromResult(new DockerDoctorResponse<ConfigSummary>
        {
            Tool = "stack_config_summary",
            Data = summary,
        });
    }
}
