using System.Globalization;
using System.Text.RegularExpressions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;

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

    public static List<int> ExtractLikelyHttpPorts(ServiceInfo service)
    {
        var candidates = ExtractPublishedPorts(service)
            .Concat(ExtractTargetPorts(service))
            .Where(port => port is 80 or 443 or 3000 or 5000 or 8000 or 8080 or 8081 or 8443)
            .Distinct()
            .OrderBy(port => port)
            .ToList();

        return candidates;
    }

    public static bool IsLikelyHttpService(ServiceInfo service)
    {
        return service.Image.Contains("nginx", StringComparison.OrdinalIgnoreCase)
            || service.Image.Contains("httpd", StringComparison.OrdinalIgnoreCase)
            || service.Image.Contains("traefik", StringComparison.OrdinalIgnoreCase)
            || service.Image.Contains("caddy", StringComparison.OrdinalIgnoreCase)
            || ExtractLikelyHttpPorts(service).Count > 0;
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

    private static bool IsErrorLine(string line)
    {
        return ErrorKeywordPattern().IsMatch(line);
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

    [GeneratedRegex(@"(?<public>\d+)->(?<private>\d+)/(tcp|udp)$", RegexOptions.IgnoreCase)]
    private static partial Regex PublishedPortPattern();

    [GeneratedRegex(@"(?:(?<public>\d+)->)?(?<private>\d+)/(tcp|udp)$", RegexOptions.IgnoreCase)]
    private static partial Regex PortPattern();

    [GeneratedRegex(@"(?<port>\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex FallbackPortPattern();

    [GeneratedRegex(@"^(?<timestamp>\d{4}-\d{2}-\d{2}[T ][^ ]+)\s+(?<message>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex TimestampedLinePattern();

    [GeneratedRegex(@"\b(error|exception|fatal|panic|refused|timeout|denied|failed|traceback)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ErrorKeywordPattern();

    [GeneratedRegex(@"\b(fatal|panic|critical|segmentation fault|oom)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CriticalKeywordPattern();

    [GeneratedRegex(@"\b(warn|warning|deprecated)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WarningKeywordPattern();

    [GeneratedRegex(@"[0-9a-f]{8}-[0-9a-f]{4}-[1-5][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}", RegexOptions.IgnoreCase)]
    private static partial Regex GuidPattern();

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
