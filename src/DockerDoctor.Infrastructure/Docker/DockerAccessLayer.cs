using Docker.DotNet;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;
using Microsoft.Extensions.Logging;

namespace DockerDoctor.Infrastructure.Docker;

/// <summary>
/// Primary implementation of <see cref="IDockerAccessLayer"/> using Docker.DotNet SDK.
/// </summary>
public class DockerAccessLayer : IDockerAccessLayer
{
    private readonly DockerClient _client;
    private readonly ILogger<DockerAccessLayer> _logger;

    public DockerAccessLayer(DockerClient client, ILogger<DockerAccessLayer> logger)
    {
        _client = client;
        _logger = logger;
    }

    public Task<HostSummary> GetHostSummaryAsync(CancellationToken ct = default)
    {
        // TODO: Implement using _client.System.GetSystemInfoAsync
        throw new NotImplementedException();
    }

    public Task<List<StackInfo>> DiscoverStacksAsync(string? projectFilter = null, CancellationToken ct = default)
    {
        // TODO: Implement by grouping containers by com.docker.compose.project label
        throw new NotImplementedException();
    }

    public Task<List<ServiceInfo>> GetServicesAsync(string projectName, CancellationToken ct = default)
    {
        // TODO: Implement using _client.Containers.ListContainersAsync with label filter
        throw new NotImplementedException();
    }

    public Task<HealthSummary> GetHealthSummaryAsync(string projectName, CancellationToken ct = default)
    {
        // TODO: Implement by inspecting each container's State.Health
        throw new NotImplementedException();
    }

    public Task<List<string>> GetContainerLogsAsync(string containerId, int tailLines = 200, CancellationToken ct = default)
    {
        // TODO: Implement using _client.Containers.GetContainerLogsAsync
        throw new NotImplementedException();
    }

    public Task<ConnectivityResult> CheckConnectivityAsync(
        string sourceContainerId,
        string targetHost,
        int targetPort,
        CancellationToken ct = default)
    {
        // TODO: Implement using docker exec to run connectivity checks inside source container
        throw new NotImplementedException();
    }

    public Task<HttpProbeResult> HttpProbeAsync(string url, CancellationToken ct = default)
    {
        // TODO: Implement using HttpClient to probe endpoints
        throw new NotImplementedException();
    }

    public Task<RecreateResult> RecreateServiceAsync(
        string projectName,
        string serviceName,
        bool dryRun = false,
        CancellationToken ct = default)
    {
        // TODO: Implement using docker compose CLI (stop, rm, up -d) with dry-run support
        throw new NotImplementedException();
    }
}
