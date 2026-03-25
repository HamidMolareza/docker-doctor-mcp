using YamlDotNet.RepresentationModel;

namespace DockerDoctor.Infrastructure.Docker;

/// <summary>
/// Parses docker-compose.yml / docker-compose.yaml files into structured data.
/// Uses YamlDotNet for deserialization.
/// </summary>
public class ComposeFileParser
{
    /// <summary>
    /// Parse a compose file and return the full document model.
    /// </summary>
    public ComposeDocument ParseDocument(string composeFilePath)
    {
        if (string.IsNullOrWhiteSpace(composeFilePath))
        {
            throw new ArgumentException("Compose file path is required.", nameof(composeFilePath));
        }

        if (!File.Exists(composeFilePath))
        {
            throw new FileNotFoundException("Compose file not found.", composeFilePath);
        }

        using var reader = File.OpenText(composeFilePath);
        var yaml = new YamlStream();
        yaml.Load(reader);

        if (yaml.Documents.Count == 0 || yaml.Documents[0].RootNode is not YamlMappingNode root)
        {
            return new ComposeDocument();
        }

        var networkDefinitions = GetNetworkDefinitions(root);
        if (!TryGetMapping(root, "services", out var servicesNode))
        {
            return new ComposeDocument
            {
                Networks = networkDefinitions,
            };
        }

        var services = new Dictionary<string, ComposeServiceDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in servicesNode.Children)
        {
            var serviceName = GetScalarValue(entry.Key);
            if (string.IsNullOrWhiteSpace(serviceName) || entry.Value is not YamlMappingNode serviceNode)
            {
                continue;
            }

            services[serviceName] = new ComposeServiceDefinition
            {
                Image = GetScalarValue(serviceNode, "image"),
                Build = GetBuildContext(serviceNode),
                Restart = GetScalarValue(serviceNode, "restart"),
                Ports = GetStringList(serviceNode, "ports"),
                Environment = GetEnvironment(serviceNode),
                Volumes = GetVolumes(serviceNode),
                Networks = GetNetworks(serviceNode),
                NetworkMode = GetScalarValue(serviceNode, "network_mode"),
                DependsOn = GetDependsOn(serviceNode),
                Healthcheck = GetHealthcheck(serviceNode),
            };
        }

        return new ComposeDocument
        {
            Services = services,
            Networks = networkDefinitions,
        };
    }

    /// <summary>
    /// Parse a compose file and return the raw service definitions.
    /// </summary>
    public Dictionary<string, ComposeServiceDefinition> Parse(string composeFilePath)
    {
        return ParseDocument(composeFilePath).Services;
    }

    private static bool TryGetMapping(YamlMappingNode node, string key, out YamlMappingNode mapping)
    {
        if (node.Children.TryGetValue(new YamlScalarNode(key), out var child) && child is YamlMappingNode childMapping)
        {
            mapping = childMapping;
            return true;
        }

        mapping = null!;
        return false;
    }

    private static string? GetScalarValue(YamlMappingNode node, string key)
    {
        return node.Children.TryGetValue(new YamlScalarNode(key), out var child)
            ? GetScalarValue(child)
            : null;
    }

    private static string? GetScalarValue(YamlNode? node)
    {
        return node switch
        {
            null => null,
            YamlScalarNode scalar => scalar.Value,
            _ => node.ToString(),
        };
    }

    private static string? GetBuildContext(YamlMappingNode serviceNode)
    {
        if (!serviceNode.Children.TryGetValue(new YamlScalarNode("build"), out var buildNode))
        {
            return null;
        }

        return buildNode switch
        {
            YamlScalarNode scalar => scalar.Value,
            YamlMappingNode mapping => GetScalarValue(mapping, "context") ?? mapping.ToString(),
            _ => buildNode.ToString(),
        };
    }

    private static List<string>? GetStringList(YamlMappingNode serviceNode, string key)
    {
        if (!serviceNode.Children.TryGetValue(new YamlScalarNode(key), out var node))
        {
            return null;
        }

        return node switch
        {
            YamlSequenceNode sequence => sequence.Children
                .Select(GetScalarValue)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Cast<string>()
                .ToList(),
            YamlScalarNode scalar when !string.IsNullOrWhiteSpace(scalar.Value) => [scalar.Value],
            YamlMappingNode mapping => mapping.Children.Keys
                .Select(GetScalarValue)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Cast<string>()
                .ToList(),
            _ => null,
        };
    }

    private static List<string>? GetVolumes(YamlMappingNode serviceNode)
    {
        if (!serviceNode.Children.TryGetValue(new YamlScalarNode("volumes"), out var node))
        {
            return null;
        }

        return node switch
        {
            YamlSequenceNode sequence => sequence.Children
                .Select(FormatVolumeEntry)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Cast<string>()
                .ToList(),
            _ => GetStringList(serviceNode, "volumes"),
        };
    }

    private static string? FormatVolumeEntry(YamlNode node)
    {
        if (node is YamlMappingNode mapping)
        {
            var source = GetScalarValue(mapping, "source");
            var target = GetScalarValue(mapping, "target");
            var readOnly = IsReadOnlyVolume(mapping);

            if (!string.IsNullOrWhiteSpace(source) && !string.IsNullOrWhiteSpace(target))
            {
                return readOnly
                    ? $"{source}:{target}:ro"
                    : $"{source}:{target}";
            }

            var type = GetScalarValue(mapping, "type");
            if (!string.IsNullOrWhiteSpace(type))
            {
                return type;
            }
        }

        return GetScalarValue(node);
    }

    private static bool IsReadOnlyVolume(YamlMappingNode mapping)
    {
        if (!mapping.Children.TryGetValue(new YamlScalarNode("read_only"), out var readOnlyNode))
        {
            return false;
        }

        var raw = GetScalarValue(readOnlyNode);
        return bool.TryParse(raw, out var isReadOnly) && isReadOnly;
    }

    private static Dictionary<string, string>? GetEnvironment(YamlMappingNode serviceNode)
    {
        if (!serviceNode.Children.TryGetValue(new YamlScalarNode("environment"), out var envNode))
        {
            return null;
        }

        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        switch (envNode)
        {
            case YamlMappingNode mapping:
                foreach (var child in mapping.Children)
                {
                    var key = GetScalarValue(child.Key);
                    if (string.IsNullOrWhiteSpace(key))
                    {
                        continue;
                    }

                    environment[key] = GetScalarValue(child.Value) ?? string.Empty;
                }
                break;

            case YamlSequenceNode sequence:
                foreach (var entry in sequence.Children.Select(GetScalarValue).Where(value => !string.IsNullOrWhiteSpace(value)))
                {
                    var splitIndex = entry!.IndexOf('=');
                    if (splitIndex < 0)
                    {
                        environment[entry] = string.Empty;
                        continue;
                    }

                    environment[entry[..splitIndex]] = entry[(splitIndex + 1)..];
                }
                break;
        }

        return environment.Count == 0 ? null : environment;
    }

    private static List<string>? GetNetworks(YamlMappingNode serviceNode)
    {
        return GetStringList(serviceNode, "networks");
    }

    private static Dictionary<string, ComposeNetworkDefinition> GetNetworkDefinitions(YamlMappingNode root)
    {
        if (!TryGetMapping(root, "networks", out var networksNode))
        {
            return new Dictionary<string, ComposeNetworkDefinition>(StringComparer.OrdinalIgnoreCase);
        }

        var definitions = new Dictionary<string, ComposeNetworkDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in networksNode.Children)
        {
            var networkKey = GetScalarValue(entry.Key);
            if (string.IsNullOrWhiteSpace(networkKey))
            {
                continue;
            }

            var definition = new ComposeNetworkDefinition
            {
                Key = networkKey,
            };

            if (entry.Value is YamlMappingNode mapping)
            {
                definition.Name = GetScalarValue(mapping, "name");
                definition.External = ParseExternalFlag(mapping);
            }

            definitions[networkKey] = definition;
        }

        return definitions;
    }

    private static bool ParseExternalFlag(YamlMappingNode node)
    {
        if (!node.Children.TryGetValue(new YamlScalarNode("external"), out var externalNode))
        {
            return false;
        }

        return externalNode switch
        {
            YamlScalarNode scalar when bool.TryParse(scalar.Value, out var result) => result,
            YamlMappingNode => true,
            _ => false,
        };
    }

    private static List<string>? GetDependsOn(YamlMappingNode serviceNode)
    {
        if (!serviceNode.Children.TryGetValue(new YamlScalarNode("depends_on"), out var dependsOnNode))
        {
            return null;
        }

        return dependsOnNode switch
        {
            YamlSequenceNode sequence => sequence.Children
                .Select(GetScalarValue)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Cast<string>()
                .ToList(),
            YamlMappingNode mapping => mapping.Children.Keys
                .Select(GetScalarValue)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Cast<string>()
                .ToList(),
            YamlScalarNode scalar when !string.IsNullOrWhiteSpace(scalar.Value) => [scalar.Value],
            _ => null,
        };
    }

    private static ComposeHealthcheck? GetHealthcheck(YamlMappingNode serviceNode)
    {
        if (!TryGetMapping(serviceNode, "healthcheck", out var healthcheckNode))
        {
            return null;
        }

        return new ComposeHealthcheck
        {
            Test = healthcheckNode.Children.TryGetValue(new YamlScalarNode("test"), out var testNode)
                ? testNode switch
                {
                    YamlSequenceNode sequence => string.Join(" ", sequence.Children.Select(GetScalarValue).Where(value => !string.IsNullOrWhiteSpace(value))),
                    _ => GetScalarValue(testNode),
                }
                : null,
            Interval = GetScalarValue(healthcheckNode, "interval"),
            Timeout = GetScalarValue(healthcheckNode, "timeout"),
            Retries = int.TryParse(GetScalarValue(healthcheckNode, "retries"), out var retries)
                ? retries
                : null,
        };
    }
}

/// <summary>
/// Represents a service block from a docker-compose.yml file.
/// </summary>
public class ComposeServiceDefinition
{
    public string? Image { get; set; }
    public string? Build { get; set; }
    public string? Restart { get; set; }
    public List<string>? Ports { get; set; }
    public Dictionary<string, string>? Environment { get; set; }
    public List<string>? Volumes { get; set; }
    public List<string>? Networks { get; set; }
    public string? NetworkMode { get; set; }
    public List<string>? DependsOn { get; set; }
    public ComposeHealthcheck? Healthcheck { get; set; }
}

public class ComposeDocument
{
    public Dictionary<string, ComposeServiceDefinition> Services { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ComposeNetworkDefinition> Networks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class ComposeNetworkDefinition
{
    public string Key { get; set; } = "";
    public string? Name { get; set; }
    public bool External { get; set; }
}

public class ComposeHealthcheck
{
    public string? Test { get; set; }
    public string? Interval { get; set; }
    public string? Timeout { get; set; }
    public int? Retries { get; set; }
}
