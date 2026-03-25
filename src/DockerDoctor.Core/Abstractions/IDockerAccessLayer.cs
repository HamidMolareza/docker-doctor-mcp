using DockerDoctor.Core.Models;

namespace DockerDoctor.Core.Abstractions;

/// <summary>
/// Abstraction over Docker Engine API operations.
/// Implementations use Docker.DotNet SDK or CLI fallback.
/// </summary>
public interface IDockerAccessLayer
{
    Task<HostSummary> GetHostSummaryAsync(CancellationToken ct = default);

    Task<List<StackInfo>> DiscoverStacksAsync(string? projectFilter = null, CancellationToken ct = default);

    Task<List<ServiceInfo>> GetServicesAsync(string projectName, CancellationToken ct = default);

    Task<HealthSummary> GetHealthSummaryAsync(string projectName, CancellationToken ct = default);

    Task<List<string>> GetContainerLogsAsync(string containerId, int tailLines = 200, CancellationToken ct = default);

    Task<ConnectivityResult> CheckConnectivityAsync(
        string sourceContainerId,
        string targetHost,
        int targetPort,
        CancellationToken ct = default);

    Task<HttpProbeResult> HttpProbeAsync(
        string url,
        string method = "GET",
        string? hostHeader = null,
        string? originHeader = null,
        CancellationToken ct = default);

    Task<RecreateResult> RecreateServiceAsync(
        string projectName,
        string serviceName,
        bool dryRun = false,
        CancellationToken ct = default);
}
