using System.Globalization;
using System.Text.RegularExpressions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Infrastructure.Docker;

namespace DockerDoctor.Mcp.Tools;

internal static partial class ToolAnalysisHelpers
{
    public static List<int> ExtractTargetPorts(ServiceInfo service)
    {
        var ports = new HashSet<int>();

        foreach (var port in service.Ports)
        {
            var match = PortPattern().Match(port);
            if (match.Success && int.TryParse(match.Groups["private"].Value, out var privatePort))
            {
                ports.Add(privatePort);
                continue;
            }

            var fallback = FallbackPortPattern().Match(port);
            if (fallback.Success && int.TryParse(fallback.Groups["port"].Value, out var directPort))
            {
                ports.Add(directPort);
            }
        }

        if (ports.Count > 0)
        {
            return ports.OrderBy(port => port).ToList();
        }

        return InferDefaultPorts(service);
    }

    public static List<int> ExtractPublishedPorts(ServiceInfo service)
    {
        var ports = new HashSet<int>();

        foreach (var port in service.Ports)
        {
            var match = PublishedPortPattern().Match(port);
            if (match.Success && int.TryParse(match.Groups["public"].Value, out var publicPort))
            {
                ports.Add(publicPort);
            }
        }

        return ports.OrderBy(port => port).ToList();
    }

    public static List<int> ExtractConfiguredTargetPorts(IEnumerable<string>? ports)
    {
        return ExtractConfiguredPorts(ports ?? [], usePublishedPort: false);
    }

    public static List<int> ExtractConfiguredPublishedPorts(IEnumerable<string>? ports)
    {
        return ExtractConfiguredPorts(ports ?? [], usePublishedPort: true);
    }

    public static List<int> ExtractPublishedTargetPorts(ServiceInfo service)
    {
        var ports = new HashSet<int>();

        foreach (var port in service.Ports)
        {
            var match = PublishedPortPattern().Match(port);
            if (match.Success && int.TryParse(match.Groups["private"].Value, out var privatePort))
            {
                ports.Add(privatePort);
            }
        }

        return ports.OrderBy(port => port).ToList();
    }

    public static List<int> ExtractLikelyHttpPorts(ServiceInfo service)
    {
        var candidates = ExtractPublishedPorts(service)
            .Concat(ExtractTargetPorts(service))
            .Where(port => port is 80 or 443 or 3000 or 5000 or 8000 or 8001 or 8080 or 8081 or 8443 or 15672 or 22300)
            .Distinct()
            .OrderBy(port => port)
            .ToList();

        return candidates;
    }

    public static bool IsLikelyHttpService(ServiceInfo service)
    {
        if (service.Image.Contains("nginx", StringComparison.OrdinalIgnoreCase)
            || service.Image.Contains("httpd", StringComparison.OrdinalIgnoreCase)
            || service.Image.Contains("traefik", StringComparison.OrdinalIgnoreCase)
            || service.Image.Contains("caddy", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (ExtractLikelyHttpPorts(service).Count > 0)
        {
            return true;
        }

        if (LooksLikeNonHttpServiceImage(service.Image))
        {
            return false;
        }

        return ExtractPublishedPorts(service).Count > 0;
    }

    public static List<ErrorCluster> ClusterErrorLines(IEnumerable<string> lines)
    {
        var clusters = lines
            .Select(ParseLogLine)
            .Where(parsed => IsErrorLine(parsed.Message))
            .GroupBy(parsed => NormalizePattern(parsed.Message), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var entries = group.ToList();
                var orderedTimestamps = entries
                    .Where(entry => entry.Timestamp.HasValue)
                    .Select(entry => entry.Timestamp!.Value)
                    .OrderBy(value => value)
                    .ToList();

                return new ErrorCluster
                {
                    Pattern = group.Key,
                    Count = entries.Count,
                    Severity = entries.Max(entry => InferSeverity(entry.Message)),
                    FirstSeen = orderedTimestamps.FirstOrDefault(),
                    LastSeen = orderedTimestamps.LastOrDefault(),
                    SampleLine = entries[0].Message,
                };
            })
            .OrderByDescending(cluster => cluster.Count)
            .ThenByDescending(cluster => cluster.Severity)
            .ThenBy(cluster => cluster.Pattern, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return clusters;
    }

    public static bool IsLoopbackOriginMismatch(ErrorCluster cluster)
    {
        return IsLoopbackOriginMismatch(cluster.Pattern)
            || IsLoopbackOriginMismatch(cluster.SampleLine);
    }

    public static List<TimelineEvent> ExtractTimelineEvents(string service, IEnumerable<string> lines, int perServiceLimit = 5)
    {
        return lines
            .Select(ParseLogLine)
            .Where(entry => entry.Timestamp.HasValue)
            .Select(entry => new
            {
                Timestamp = entry.Timestamp!.Value,
                Event = CreateTimelineEvent(service, entry.Message),
            })
            .Where(entry => entry.Event is not null)
            .OrderByDescending(entry => entry.Timestamp)
            .Take(Math.Max(1, perServiceLimit))
            .Select(entry => new TimelineEvent
            {
                Timestamp = entry.Timestamp,
                Service = entry.Event!.Service,
                EventType = entry.Event.EventType,
                Detail = entry.Event.Detail,
            })
            .OrderByDescending(entry => entry.Timestamp)
            .ToList();
    }

    public static string BuildValidationSummary(int findingCount, bool valid)
    {
        return findingCount == 0
            ? "No validation findings detected."
            : valid
                ? $"{findingCount} validation finding(s); none are blocking."
                : $"{findingCount} validation finding(s); blocking issues detected.";
    }

    private static (DateTime? Timestamp, string Message) ParseLogLine(string rawLine)
    {
        var match = TimestampedLinePattern().Match(rawLine);
        if (match.Success
            && DateTime.TryParse(
                match.Groups["timestamp"].Value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var timestamp))
        {
            return (timestamp, match.Groups["message"].Value.Trim());
        }

        return (null, rawLine.Trim());
    }

    private static TimelineEvent? CreateTimelineEvent(string service, string message)
    {
        if (CriticalKeywordPattern().IsMatch(message) || ErrorKeywordPattern().IsMatch(message))
        {
            return new TimelineEvent
            {
                Service = service,
                EventType = "error",
                Detail = message,
            };
        }

        if (WarningKeywordPattern().IsMatch(message))
        {
            return new TimelineEvent
            {
                Service = service,
                EventType = "warning",
                Detail = message,
            };
        }

        if (LifecycleKeywordPattern().IsMatch(message))
        {
            return new TimelineEvent
            {
                Service = service,
                EventType = "lifecycle",
                Detail = message,
            };
        }

        return null;
    }

    private static bool IsErrorLine(string line)
    {
        return ErrorKeywordPattern().IsMatch(line);
    }

    private static bool IsLoopbackOriginMismatch(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.Contains("invalid origin", StringComparison.OrdinalIgnoreCase)
            && (text.Contains("http://localhost", StringComparison.OrdinalIgnoreCase)
                || text.Contains("http://127.0.0.1", StringComparison.OrdinalIgnoreCase));
    }

    private static Severity InferSeverity(string line)
    {
        if (CriticalKeywordPattern().IsMatch(line))
        {
            return Severity.Critical;
        }

        if (WarningKeywordPattern().IsMatch(line))
        {
            return Severity.Warning;
        }

        return Severity.Error;
    }

    private static string NormalizePattern(string line)
    {
        var normalized = GuidPattern().Replace(line, "<guid>");
        normalized = NumberPattern().Replace(normalized, "<num>");
        normalized = WhitespacePattern().Replace(normalized, " ").Trim();
        return normalized.Length == 0 ? "<empty>" : normalized;
    }

    private static List<int> InferDefaultPorts(ServiceInfo service)
    {
        var image = service.Image;

        if (image.Contains("postgres", StringComparison.OrdinalIgnoreCase))
        {
            return [5432];
        }

        if (image.Contains("redis", StringComparison.OrdinalIgnoreCase))
        {
            return [6379];
        }

        if (image.Contains("nginx", StringComparison.OrdinalIgnoreCase))
        {
            return [80];
        }

        if (image.Contains("mysql", StringComparison.OrdinalIgnoreCase))
        {
            return [3306];
        }

        return [];
    }

    private static bool LooksLikeNonHttpServiceImage(string image)
    {
        return image.Contains("postgres", StringComparison.OrdinalIgnoreCase)
            || image.Contains("mysql", StringComparison.OrdinalIgnoreCase)
            || image.Contains("mariadb", StringComparison.OrdinalIgnoreCase)
            || image.Contains("mssql", StringComparison.OrdinalIgnoreCase)
            || image.Contains("/mongo", StringComparison.OrdinalIgnoreCase)
            || image.StartsWith("mongo", StringComparison.OrdinalIgnoreCase)
            || image.Contains("redis", StringComparison.OrdinalIgnoreCase)
            || image.Contains("rabbitmq", StringComparison.OrdinalIgnoreCase);
    }

    public static List<string> NormalizeExpectedNetworks(
        string project,
        ComposeServiceDefinition service,
        IReadOnlyDictionary<string, ComposeNetworkDefinition> networkDefinitions)
    {
        if (!string.IsNullOrWhiteSpace(service.NetworkMode))
        {
            return NormalizeNetworkMode(service.NetworkMode);
        }

        if (service.Networks is null || service.Networks.Count == 0)
        {
            return ResolveDefaultNetwork(project, networkDefinitions);
        }

        return service.Networks
            .Select(network => ResolveNetworkName(project, network, networkDefinitions))
            .Where(network => !string.IsNullOrWhiteSpace(network))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(network => network, StringComparer.OrdinalIgnoreCase)
            .ToList()!;
    }

    public static List<string> NormalizeRuntimeNetworks(IEnumerable<string> runtimeNetworks)
    {
        return runtimeNetworks
            .Where(network => !string.IsNullOrWhiteSpace(network))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(network => network, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<int> ExtractConfiguredPorts(IEnumerable<string> ports, bool usePublishedPort)
    {
        var values = new HashSet<int>();

        foreach (var port in ports)
        {
            var mapping = ParseConfiguredPortMapping(port);
            var candidate = usePublishedPort ? mapping.PublicPort : mapping.PrivatePort;
            if (candidate.HasValue)
            {
                values.Add(candidate.Value);
            }
        }

        return values.OrderBy(port => port).ToList();
    }

    private static List<string> NormalizeNetworkMode(string networkMode)
    {
        var normalized = networkMode.Trim();
        return string.IsNullOrWhiteSpace(normalized)
            ? []
            : [normalized];
    }

    private static List<string> ResolveDefaultNetwork(
        string project,
        IReadOnlyDictionary<string, ComposeNetworkDefinition> networkDefinitions)
    {
        if (networkDefinitions.TryGetValue("default", out var network))
        {
            var resolved = ResolveNetworkName(project, network.Key, networkDefinitions);
            return string.IsNullOrWhiteSpace(resolved) ? [] : [resolved];
        }

        return [$"{project}_default"];
    }

    private static string ResolveNetworkName(
        string project,
        string networkKey,
        IReadOnlyDictionary<string, ComposeNetworkDefinition> networkDefinitions)
    {
        if (!networkDefinitions.TryGetValue(networkKey, out var definition))
        {
            return networkKey.Equals("default", StringComparison.OrdinalIgnoreCase)
                ? $"{project}_default"
                : $"{project}_{networkKey}";
        }

        if (!string.IsNullOrWhiteSpace(definition.Name))
        {
            return definition.Name;
        }

        return definition.Key.Equals("default", StringComparison.OrdinalIgnoreCase)
            ? $"{project}_default"
            : $"{project}_{definition.Key}";
    }

    private static (int? PublicPort, int? PrivatePort) ParseConfiguredPortMapping(string raw)
    {
        var normalized = raw.Split('/', 2, StringSplitOptions.TrimEntries)[0];
        var segments = normalized
            .Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        if (segments.Count == 1 && int.TryParse(segments[0], out var directPort))
        {
            return (directPort, directPort);
        }

        if (segments.Count >= 2)
        {
            var privateCandidate = segments[^1];
            var publicCandidate = segments[^2];

            if (int.TryParse(publicCandidate, out var publicPort)
                && int.TryParse(privateCandidate, out var privatePort))
            {
                return (publicPort, privatePort);
            }
        }

        return (null, null);
    }

    private static Regex PublishedPortPattern() => PublishedPortPatternRegex;

    private static Regex PortPattern() => PortPatternRegex;

    private static Regex FallbackPortPattern() => FallbackPortPatternRegex;

    private static Regex TimestampedLinePattern() => TimestampedLinePatternRegex;

    private static Regex ErrorKeywordPattern() => ErrorKeywordPatternRegex;

    private static Regex CriticalKeywordPattern() => CriticalKeywordPatternRegex;

    private static Regex WarningKeywordPattern() => WarningKeywordPatternRegex;

    private static Regex GuidPattern() => GuidPatternRegex;

    private static Regex NumberPattern() => NumberPatternRegex;

    private static Regex WhitespacePattern() => WhitespacePatternRegex;

    private static readonly Regex PublishedPortPatternRegex = new(@"(?<public>\d+)->(?<private>\d+)/(tcp|udp)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PortPatternRegex = new(@"(?:(?<public>\d+)->)?(?<private>\d+)/(tcp|udp)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FallbackPortPatternRegex = new(@"(?<port>\d+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TimestampedLinePatternRegex = new(@"^(?<timestamp>\d{4}-\d{2}-\d{2}[T ][^ ]+)\s+(?<message>.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ErrorKeywordPatternRegex = new(@"\b(error|exception|fatal|panic|refused|timeout|denied|failed|traceback)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CriticalKeywordPatternRegex = new(@"\b(fatal|panic|critical|segmentation fault|oom)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex WarningKeywordPatternRegex = new(@"\b(warn|warning|deprecated)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LifecycleKeywordPatternRegex = new(@"\b(started|starting|listening|ready|healthy|unhealthy|stopped|shutdown|restarting)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GuidPatternRegex = new(@"[0-9a-f]{8}-[0-9a-f]{4}-[1-5][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NumberPatternRegex = new(@"\d+", RegexOptions.Compiled);
    private static readonly Regex WhitespacePatternRegex = new(@"\s+", RegexOptions.Compiled);

    private static Regex LifecycleKeywordPattern() => LifecycleKeywordPatternRegex;
}
