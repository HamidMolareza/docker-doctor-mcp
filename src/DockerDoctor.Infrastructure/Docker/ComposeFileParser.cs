namespace DockerDoctor.Infrastructure.Docker;

/// <summary>
/// Parses docker-compose.yml / docker-compose.yaml files into structured data.
/// Uses YamlDotNet for deserialization.
/// </summary>
public class ComposeFileParser
{
    /// <summary>
    /// Parse a compose file and return the raw service definitions.
    /// </summary>
    public Dictionary<string, ComposeServiceDefinition> Parse(string composeFilePath)
    {
        // TODO: Implement using YamlDotNet deserialization
        throw new NotImplementedException();
    }
}

/// <summary>
/// Represents a service block from a docker-compose.yml file.
/// </summary>
public class ComposeServiceDefinition
{
    public string? Image { get; set; }
    public string? Build { get; set; }
    public List<string>? Ports { get; set; }
    public Dictionary<string, string>? Environment { get; set; }
    public List<string>? Volumes { get; set; }
    public List<string>? Networks { get; set; }
    public List<string>? DependsOn { get; set; }
    public ComposeHealthcheck? Healthcheck { get; set; }
}

public class ComposeHealthcheck
{
    public string? Test { get; set; }
    public string? Interval { get; set; }
    public string? Timeout { get; set; }
    public int? Retries { get; set; }
}
