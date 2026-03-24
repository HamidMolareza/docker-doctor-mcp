using System.ComponentModel;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackFixSuggestionsTool
{
    [McpServerTool(Name = "stack_fix_suggestions"),
     Description("Analyzes stack health, logs, and connectivity to produce prioritized, evidence-backed fix suggestions with remediation steps and safety levels.")]
    public async Task<DockerDoctorResponse<List<FixSuggestion>>> ExecuteAsync(
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        CancellationToken ct = default)
    {
        // TODO: Aggregate health, error, and connectivity data to generate ranked suggestions
        var suggestions = new List<FixSuggestion>();

        return new DockerDoctorResponse<List<FixSuggestion>>
        {
            Tool = "stack_fix_suggestions",
            Data = suggestions,
        };
    }
}
