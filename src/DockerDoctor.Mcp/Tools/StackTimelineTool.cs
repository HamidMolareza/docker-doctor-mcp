using System.ComponentModel;
using System.Diagnostics;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Middleware;
using ModelContextProtocol.Server;

namespace DockerDoctor.Mcp.Tools;

[McpServerToolType]
public sealed class StackTimelineTool
{
    [McpServerTool(Name = "stack_timeline"),
     Description("Builds a lightweight recent event timeline for a stack using container metadata and recent logs, including starts, restarts, warnings, and errors.")]
    public async Task<DockerDoctorResponse<StackTimelineResult>> ExecuteAsync(
        DockerDoctorResponseFactory responses,
        IDockerAccessLayer docker,
        [Description("Docker Compose project name")] string project,
        [Description("Number of recent log lines to inspect per service")] int tailLines = 80,
        [Description("Maximum number of timeline events to return")] int maxEvents = 20,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var services = await docker.GetServicesAsync(project, ct);
        var events = new List<TimelineEvent>();

        foreach (var service in services)
        {
            if (service.LastStarted.HasValue)
            {
                events.Add(new TimelineEvent
                {
                    Timestamp = service.LastStarted.Value.UtcDateTime,
                    Service = service.Name,
                    EventType = service.RestartCount > 0 ? "service_restarted" : "service_started",
                    Detail = service.RestartCount > 0
                        ? $"Service last started after {service.RestartCount} restart(s)."
                        : "Service start detected from container metadata.",
                });
            }

            if (service.LastExitCode.HasValue && service.LastExitCode.Value != 0 && service.LastStarted.HasValue)
            {
                events.Add(new TimelineEvent
                {
                    Timestamp = service.LastStarted.Value.UtcDateTime,
                    Service = service.Name,
                    EventType = "last_exit_non_zero",
                    Detail = $"Container reported last exit code {service.LastExitCode.Value}.",
                });
            }

            if (service.ContainerId is null)
            {
                continue;
            }

            var logs = await docker.GetContainerLogsAsync(service.ContainerId, Math.Max(10, tailLines), ct);
            events.AddRange(ToolAnalysisHelpers.ExtractTimelineEvents(service.Name, logs, perServiceLimit: 6));
        }

        var orderedEvents = events
            .OrderByDescending(entry => entry.Timestamp)
            .ThenBy(entry => entry.Service, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, maxEvents))
            .ToList();

        var result = new StackTimelineResult
        {
            Project = project,
            EventCount = orderedEvents.Count,
            Summary = BuildSummary(orderedEvents),
            Events = orderedEvents,
        };

        stopwatch.Stop();
        return responses.Success(
            "stack_timeline",
            result,
            stopwatch.ElapsedMilliseconds,
            evidence: orderedEvents.Select(entry => $"{entry.Service}: {entry.EventType}").ToList(),
            suggestions: ["Use stack_recent_errors or stack_validate to drill deeper into failing services."],
            rawEquivalentTokens: 360);
    }

    private static string BuildSummary(IReadOnlyCollection<TimelineEvent> events)
    {
        if (events.Count == 0)
        {
            return "No recent timeline events were extracted from service metadata or logs.";
        }

        var grouped = events
            .GroupBy(entry => entry.EventType, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .Select(group => $"{group.Key}: {group.Count()}")
            .ToList();

        return $"Recent timeline includes {events.Count} event(s): {string.Join(", ", grouped)}.";
    }
}
