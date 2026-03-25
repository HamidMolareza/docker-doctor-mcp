using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Diagnostics;
using System.Text;
using Docker.DotNet.Models;
using Docker.DotNet;
using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using Microsoft.Extensions.Logging;
using CoreServiceInfo = DockerDoctor.Core.Models.ServiceInfo;

namespace DockerDoctor.Infrastructure.Docker;

/// <summary>
/// Primary implementation of <see cref="IDockerAccessLayer"/> using Docker.DotNet SDK.
/// </summary>
public class DockerAccessLayer : IDockerAccessLayer
{
    private const string ComposeProjectLabel = "com.docker.compose.project";
    private const string ComposeServiceLabel = "com.docker.compose.service";
    private const string ComposeConfigFilesLabel = "com.docker.compose.project.config_files";
    private const string ComposeWorkingDirLabel = "com.docker.compose.project.working_dir";
    private const string ComposeEnvironmentFileLabel = "com.docker.compose.project.environment_file";
    private const string ComposeDependsOnLabel = "com.docker.compose.depends_on";
    private static readonly TimeSpan ConnectivityTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan HttpProbeTimeout = TimeSpan.FromSeconds(10);

    private readonly DockerClient _client;
    private readonly ILogger<DockerAccessLayer> _logger;
    private readonly Func<HttpMessageHandler> _httpMessageHandlerFactory;

    public DockerAccessLayer(
        DockerClient client,
        ILogger<DockerAccessLayer> logger,
        Func<HttpMessageHandler>? httpMessageHandlerFactory = null)
    {
        _client = client;
        _logger = logger;
        _httpMessageHandlerFactory = httpMessageHandlerFactory
            ?? (() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
            });
    }

    public async Task<HostSummary> GetHostSummaryAsync(CancellationToken ct = default)
    {
        _logger.LogDebug("Collecting Docker host summary");
        var composeVersionTask = TryGetComposeVersionAsync(ct);
        var infoTask = _client.System.GetSystemInfoAsync(ct);
        var imagesTask = _client.Images.ListImagesAsync(new ImagesListParameters { All = true }, ct);
        var networksTask = _client.Networks.ListNetworksAsync(new NetworksListParameters(), ct);
        var volumesTask = _client.Volumes.ListAsync(new VolumesListParameters(), ct);
        var containersTask = _client.Containers.ListContainersAsync(new ContainersListParameters { All = true }, ct);

        await Task.WhenAll(infoTask, imagesTask, networksTask, volumesTask, containersTask, composeVersionTask);

        var info = await infoTask;
        var images = await imagesTask;
        var networks = await networksTask;
        var volumes = await volumesTask;
        var containers = await containersTask;

        var diskUsageSummary = BuildDiskUsageSummary(images.ToList(), volumes?.Volumes?.ToList());
        _logger.LogDebug(
            "Docker host summary collected. Containers={TotalContainers}, Running={RunningContainers}, Images={TotalImages}, Networks={NetworkCount}, Volumes={VolumeCount}",
            ToInt(info.Containers),
            ToInt(info.ContainersRunning),
            images.Count,
            networks.Count,
            volumes?.Volumes?.Count ?? 0);

        return new HostSummary
        {
            DaemonAvailable = true,
            DockerVersion = info.ServerVersion ?? string.Empty,
            ComposeVersion = await composeVersionTask,
            Os = info.OperatingSystem ?? info.OSVersion ?? info.OSType ?? string.Empty,
            Architecture = info.Architecture ?? string.Empty,
            TotalContainers = ToInt(info.Containers),
            RunningContainers = ToInt(info.ContainersRunning),
            StoppedContainers = ToInt(info.ContainersStopped),
            RestartingContainers = containers.Count(container =>
                string.Equals(container.State, "restarting", StringComparison.OrdinalIgnoreCase)),
            TotalImages = images.Count,
            NetworkCount = networks.Count,
            VolumeCount = volumes?.Volumes?.Count ?? 0,
            Networks = networks
                .Select(network => network.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList()!,
            DiskUsageSummary = diskUsageSummary,
        };
    }

    public async Task<List<StackInfo>> DiscoverStacksAsync(string? projectFilter = null, CancellationToken ct = default)
    {
        _logger.LogDebug("Discovering stacks. ProjectFilter={ProjectFilter}", projectFilter);
        var containers = await _client.Containers.ListContainersAsync(
            new ContainersListParameters { All = true },
            ct);

        var groupedContainers = containers
            .GroupBy(GetStackIdentity, StringComparer.OrdinalIgnoreCase)
            .Where(group => string.IsNullOrWhiteSpace(projectFilter)
                || string.Equals(group.Key, projectFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var stackTasks = groupedContainers.Select(group =>
            BuildStackInfoAsync(
                group.Key,
                group.ToList(),
                group.All(IsStandaloneContainer),
                ct));

        var stacks = await Task.WhenAll(stackTasks);

        var discoveredStacks = stacks
            .OrderBy(stack => stack.ProjectName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _logger.LogDebug("Discovered {StackCount} stack(s)", discoveredStacks.Count);

        return discoveredStacks;
    }

    public async Task<List<CoreServiceInfo>> GetServicesAsync(string projectName, CancellationToken ct = default)
    {
        _logger.LogDebug("Discovering services for project {ProjectName}", projectName);
        var containers = await _client.Containers.ListContainersAsync(
            new ContainersListParameters { All = true },
            ct);

        var matchingContainers = containers
            .Where(container => string.Equals(GetStackIdentity(container), projectName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matchingContainers.Count == 0)
        {
            _logger.LogInformation("No containers found for project {ProjectName}", projectName);
            return [];
        }

        var services = await BuildServiceInfosAsync(matchingContainers, ct);

        var orderedServices = services
            .OrderBy(service => service.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _logger.LogDebug("Resolved {ServiceCount} service(s) for project {ProjectName}", orderedServices.Count, projectName);

        return orderedServices;
    }

    public async Task<HealthSummary> GetHealthSummaryAsync(string projectName, CancellationToken ct = default)
    {
        var services = await GetServicesAsync(projectName, ct);
        var issues = BuildHealthIssues(services);
        var suspectedFailingServices = services
            .Where(IsLikelyFailingService)
            .Select(service => service.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var overallStatus = DetermineOverallHealth(services);

        return new HealthSummary
        {
            OverallStatus = overallStatus,
            Services = services.Select(service => new ServiceHealthEntry
            {
                Name = service.Name,
                RunningState = service.Status,
                Status = service.Health,
                Classification = ClassifyServiceHealth(service),
                RestartCount = service.RestartCount,
                ExitCode = service.LastExitCode,
                LastStarted = service.LastStarted?.UtcDateTime,
                Ports = service.Ports,
            }).ToList(),
            Issues = issues,
            SuspectedFailingServices = suspectedFailingServices,
            TopHealthBlockers = issues
                .OrderByDescending(issue => issue.Severity)
                .ThenBy(issue => issue.Service, StringComparer.OrdinalIgnoreCase)
                .Select(issue => issue.Message)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(3)
                .ToList(),
        };
    }

    public async Task<List<string>> GetContainerLogsAsync(string containerId, int tailLines = 200, CancellationToken ct = default)
    {
        using var stream = await _client.Containers.GetContainerLogsAsync(
            containerId,
            false,
            new ContainerLogsParameters
            {
                ShowStdout = true,
                ShowStderr = true,
                Tail = Math.Max(1, tailLines).ToString(CultureInfo.InvariantCulture),
                Timestamps = true,
            },
            ct);

        var (stdout, stderr) = await stream.ReadOutputToEndAsync(ct);
        var combined = string.Join(
            '\n',
            new[] { stdout, stderr }
                .Where(chunk => !string.IsNullOrWhiteSpace(chunk)));

        return combined
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .TakeLast(Math.Max(1, tailLines))
            .ToList();
    }

    public async Task<ConnectivityResult> CheckConnectivityAsync(
        string sourceContainerId,
        string targetHost,
        int targetPort,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var sourceInspection = await _client.Containers.InspectContainerAsync(sourceContainerId, ct);
        var sourceNetworks = sourceInspection.NetworkSettings?.Networks?.Keys
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? [];

        var resolution = await ResolveTargetAddressAsync(targetHost, sourceNetworks, ct);
        if (resolution.Address is null)
        {
            return new ConnectivityResult
            {
                SourceService = ResolveSourceServiceName(sourceInspection),
                TargetService = targetHost,
                TargetPort = targetPort,
                Status = ConnectivityStatus.DnsFailure,
                Resolves = false,
                TcpReachable = false,
                LikelyLayer = "dns",
                Detail = resolution.Detail,
            };
        }

        try
        {
            using var client = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(ConnectivityTimeout);

            await client.ConnectAsync(resolution.Address, targetPort, timeoutCts.Token);
            stopwatch.Stop();
            _logger.LogDebug(
                "Connectivity probe reachable from {SourceContainerId} to {TargetHost}:{TargetPort} in {LatencyMs}ms",
                sourceContainerId,
                targetHost,
                targetPort,
                stopwatch.Elapsed.TotalMilliseconds);

            return new ConnectivityResult
            {
                SourceService = ResolveSourceServiceName(sourceInspection),
                TargetService = targetHost,
                TargetPort = targetPort,
                Status = ConnectivityStatus.Reachable,
                Resolves = true,
                TargetIp = resolution.Address.ToString(),
                TcpReachable = true,
                LikelyLayer = "tcp",
                LatencyMs = stopwatch.Elapsed.TotalMilliseconds,
                Detail = resolution.Detail,
            };
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Connectivity probe timed out from {SourceContainerId} to {TargetHost}:{TargetPort}", sourceContainerId, targetHost, targetPort);
            return new ConnectivityResult
            {
                SourceService = ResolveSourceServiceName(sourceInspection),
                TargetService = targetHost,
                TargetPort = targetPort,
                Status = ConnectivityStatus.TcpTimeout,
                Resolves = true,
                TargetIp = resolution.Address.ToString(),
                TcpReachable = false,
                LikelyLayer = "tcp",
                Detail = $"{resolution.Detail}; TCP probe timed out after {ConnectivityTimeout.TotalSeconds:0} seconds.",
            };
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
        {
            _logger.LogWarning(ex, "Connectivity probe was refused from {SourceContainerId} to {TargetHost}:{TargetPort}", sourceContainerId, targetHost, targetPort);
            return new ConnectivityResult
            {
                SourceService = ResolveSourceServiceName(sourceInspection),
                TargetService = targetHost,
                TargetPort = targetPort,
                Status = ConnectivityStatus.TcpRefused,
                Resolves = true,
                TargetIp = resolution.Address.ToString(),
                TcpReachable = false,
                LikelyLayer = "tcp",
                Detail = $"{resolution.Detail}; target refused the TCP connection.",
            };
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.HostUnreachable)
        {
            _logger.LogWarning(ex, "Connectivity probe reported host unreachable from {SourceContainerId} to {TargetHost}:{TargetPort}", sourceContainerId, targetHost, targetPort);
            return new ConnectivityResult
            {
                SourceService = ResolveSourceServiceName(sourceInspection),
                TargetService = targetHost,
                TargetPort = targetPort,
                Status = ConnectivityStatus.HostUnreachable,
                Resolves = true,
                TargetIp = resolution.Address.ToString(),
                TcpReachable = false,
                LikelyLayer = "network",
                Detail = $"{resolution.Detail}; host was unreachable: {ex.Message}",
            };
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "Connectivity probe failed from {SourceContainerId} to {TargetHost}:{TargetPort}", sourceContainerId, targetHost, targetPort);
            return new ConnectivityResult
            {
                SourceService = ResolveSourceServiceName(sourceInspection),
                TargetService = targetHost,
                TargetPort = targetPort,
                Status = ConnectivityStatus.Unknown,
                Resolves = true,
                TargetIp = resolution.Address.ToString(),
                TcpReachable = false,
                LikelyLayer = "network",
                Detail = $"{resolution.Detail}; socket probe failed: {ex.Message}",
            };
        }
    }

    public async Task<HttpProbeResult> HttpProbeAsync(
        string url,
        string method = "GET",
        string? hostHeader = null,
        string? originHeader = null,
        CancellationToken ct = default)
    {
        var requestUri = new Uri(url, UriKind.Absolute);
        using var handler = _httpMessageHandlerFactory();
        using var client = new HttpClient(handler)
        {
            Timeout = HttpProbeTimeout,
        };

        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), requestUri);
            if (!string.IsNullOrWhiteSpace(hostHeader))
            {
                request.Headers.Host = hostHeader;
            }

            if (!string.IsNullOrWhiteSpace(originHeader))
            {
                request.Headers.TryAddWithoutValidation("Origin", originHeader);
            }

            using var response = await client.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var requestHeaders = BuildRequestHeaderSummary(request, requestUri, originHeader);
            stopwatch.Stop();
            _logger.LogDebug(
                "HTTP probe completed for {Url} with status {StatusCode} in {DurationMs}ms",
                requestUri,
                (int)response.StatusCode,
                stopwatch.Elapsed.TotalMilliseconds);

            return new HttpProbeResult
            {
                Service = requestUri.Host,
                Method = method.ToUpperInvariant(),
                Url = requestUri.ToString(),
                HostHeader = hostHeader,
                OriginHeader = originHeader,
                StatusCode = (int)response.StatusCode,
                ResponseTimeMs = stopwatch.Elapsed.TotalMilliseconds,
                BodyPreview = string.IsNullOrWhiteSpace(body)
                    ? null
                    : body[..Math.Min(body.Length, 300)],
                RequestHeaders = requestHeaders,
                Headers = response.Headers
                    .Concat(response.Content.Headers)
                    .GroupBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key,
                        group => string.Join(", ", group.SelectMany(item => item.Value)),
                        StringComparer.OrdinalIgnoreCase),
                Error = response.IsSuccessStatusCode ? null : $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}",
                TlsValid = requestUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ? true : null,
                Interpretation = InterpretHttpResponse((int)response.StatusCode, response.ReasonPhrase, body, originHeader),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            stopwatch.Stop();
            _logger.LogWarning(ex, "HTTP probe failed for {Url} using method {Method}", requestUri, method);

            return new HttpProbeResult
            {
                Service = requestUri.Host,
                Method = method.ToUpperInvariant(),
                Url = requestUri.ToString(),
                HostHeader = hostHeader,
                OriginHeader = originHeader,
                ResponseTimeMs = stopwatch.Elapsed.TotalMilliseconds,
                RequestHeaders = BuildRequestHeaderSummary(requestUri, hostHeader, originHeader),
                Error = ex is TaskCanceledException && !ct.IsCancellationRequested
                    ? $"HTTP probe timed out after {HttpProbeTimeout.TotalSeconds:0} seconds"
                    : ex.Message,
                TlsValid = requestUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ? false : null,
                Interpretation = ex is TaskCanceledException && !ct.IsCancellationRequested
                    ? "Request timed out before the application responded."
                    : "Transport-level HTTP request failure.",
            };
        }
    }

    private static Dictionary<string, string> BuildRequestHeaderSummary(
        HttpRequestMessage request,
        Uri requestUri,
        string? originHeader)
    {
        var headers = BuildRequestHeaderSummary(requestUri, request.Headers.Host, originHeader);

        foreach (var header in request.Headers)
        {
            if (string.Equals(header.Key, "Host", StringComparison.OrdinalIgnoreCase)
                || string.Equals(header.Key, "Origin", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            headers[header.Key] = string.Join(", ", header.Value);
        }

        return headers;
    }

    private static Dictionary<string, string> BuildRequestHeaderSummary(
        Uri requestUri,
        string? hostHeader,
        string? originHeader)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Host"] = string.IsNullOrWhiteSpace(hostHeader) ? requestUri.Authority : hostHeader,
        };

        if (!string.IsNullOrWhiteSpace(originHeader))
        {
            headers["Origin"] = originHeader;
        }

        return headers;
    }

    public async Task<RecreateResult> RecreateServiceAsync(
        string projectName,
        string serviceName,
        bool dryRun = false,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var services = await GetServicesAsync(projectName, ct);
        var existingService = services.FirstOrDefault(service =>
            string.Equals(service.Name, serviceName, StringComparison.OrdinalIgnoreCase));

        if (existingService is null)
        {
            _logger.LogWarning("Service {ServiceName} was not found in project {ProjectName} during recreate", serviceName, projectName);
            throw new InvalidOperationException($"Service '{serviceName}' was not found in project '{projectName}'.");
        }

        var stack = (await DiscoverStacksAsync(projectName, ct))
            .FirstOrDefault(candidate => string.Equals(candidate.ProjectName, projectName, StringComparison.OrdinalIgnoreCase));

        var actionPlan = new List<string>
        {
            $"Validate stack '{projectName}' and locate service '{serviceName}'",
            $"Run docker compose up -d --no-deps --force-recreate {serviceName}",
            "Refresh service state after compose completes",
        };

        if (dryRun)
        {
            stopwatch.Stop();
            _logger.LogDebug("Dry-run recreate prepared for {ProjectName}/{ServiceName}", projectName, serviceName);
            return new RecreateResult
            {
                Service = serviceName,
                DryRun = true,
                ActionsTaken = actionPlan,
                PreviousStatus = existingService.Status,
                NewStatus = existingService.Status,
                ValidationSummary = "Dry-run only; no container changes applied.",
                DurationMs = stopwatch.ElapsedMilliseconds,
            };
        }

        var arguments = BuildComposeArguments(stack, projectName, serviceName);
        var processStartInfo = new ProcessStartInfo
        {
            FileName = "docker",
            WorkingDirectory = ResolveComposeWorkingDirectory(stack),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (var argument in arguments)
        {
            processStartInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(processStartInfo)
            ?? throw new InvalidOperationException("Failed to start docker compose process.");

        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        if (process.ExitCode != 0)
        {
            _logger.LogError(
                "docker compose recreate failed for {ProjectName}/{ServiceName} with exit code {ExitCode}",
                projectName,
                serviceName,
                process.ExitCode);
            throw new InvalidOperationException(
                $"docker compose exited with code {process.ExitCode}: {string.Join(" | ", new[] { stdout, stderr }.Where(value => !string.IsNullOrWhiteSpace(value)))}");
        }

        var refreshedService = (await GetServicesAsync(projectName, ct))
            .FirstOrDefault(service => string.Equals(service.Name, serviceName, StringComparison.OrdinalIgnoreCase));

        stopwatch.Stop();
        _logger.LogDebug(
            "Recreate completed for {ProjectName}/{ServiceName}. PreviousStatus={PreviousStatus}, NewStatus={NewStatus}",
            projectName,
            serviceName,
            existingService.Status,
            refreshedService?.Status ?? "unknown");

        return new RecreateResult
        {
            Service = serviceName,
            DryRun = false,
            ActionsTaken = actionPlan,
            PreviousStatus = existingService.Status,
            NewStatus = refreshedService?.Status ?? "unknown",
            ValidationSummary = BuildRecreateValidationSummary(existingService, refreshedService, stdout, stderr),
            DurationMs = stopwatch.ElapsedMilliseconds,
        };
    }

    private async Task<StackInfo> BuildStackInfoAsync(
        string projectName,
        IReadOnlyList<ContainerListResponse> containers,
        bool standalone,
        CancellationToken ct)
    {
        var inspections = await InspectContainersAsync(containers, ct);
        var services = BuildServiceInfos(containers, inspections);

        var composeFiles = containers
            .SelectMany(container => SplitLabel(container.Labels, ComposeConfigFilesLabel))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var envFiles = containers
            .SelectMany(container => SplitLabel(container.Labels, ComposeEnvironmentFileLabel))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var bindMounts = inspections
            .SelectMany(inspection => inspection.Value.Mounts ?? [])
            .Where(mount => string.Equals(mount.Type, "bind", StringComparison.OrdinalIgnoreCase))
            .Select(mount => string.IsNullOrWhiteSpace(mount.Destination)
                ? mount.Source
                : $"{mount.Source}:{mount.Destination}")
            .Where(mount => !string.IsNullOrWhiteSpace(mount))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(mount => mount, StringComparer.OrdinalIgnoreCase)
            .ToList()!;

        var volumes = inspections
            .SelectMany(inspection => inspection.Value.Mounts ?? [])
            .Where(mount => string.Equals(mount.Type, "volume", StringComparison.OrdinalIgnoreCase))
            .Select(mount => !string.IsNullOrWhiteSpace(mount.Name) ? mount.Name : mount.Source)
            .Where(volume => !string.IsNullOrWhiteSpace(volume))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(volume => volume, StringComparer.OrdinalIgnoreCase)
            .ToList()!;

        var workingDirectory = containers
            .Select(container => GetLabelValue(container.Labels, ComposeWorkingDirLabel))
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        return new StackInfo
        {
            ProjectName = projectName,
            ComposeFile = composeFiles.Count == 1 ? composeFiles[0] : composeFiles.FirstOrDefault(),
            ComposeFiles = composeFiles,
            WorkingDir = workingDirectory,
            EnvFiles = envFiles,
            BindMounts = bindMounts,
            Services = services,
            Networks = services
                .SelectMany(service => service.Networks)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(network => network, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Volumes = volumes,
            Standalone = standalone,
        };
    }

    private async Task<List<CoreServiceInfo>> BuildServiceInfosAsync(
        IReadOnlyList<ContainerListResponse> containers,
        CancellationToken ct)
    {
        var inspections = await InspectContainersAsync(containers, ct);
        return BuildServiceInfos(containers, inspections);
    }

    private List<CoreServiceInfo> BuildServiceInfos(
        IReadOnlyList<ContainerListResponse> containers,
        IReadOnlyDictionary<string, ContainerInspectResponse> inspections)
    {
        return containers
            .Select(container => MapServiceInfo(container, inspections[container.ID]))
            .ToList();
    }

    private async Task<IReadOnlyDictionary<string, ContainerInspectResponse>> InspectContainersAsync(
        IReadOnlyList<ContainerListResponse> containers,
        CancellationToken ct)
    {
        var inspectTasks = containers
            .Select(async container => new KeyValuePair<string, ContainerInspectResponse>(
                container.ID,
                await _client.Containers.InspectContainerAsync(container.ID, ct)))
            .ToList();

        var inspectionPairs = await Task.WhenAll(inspectTasks);
        return inspectionPairs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
    }

    private CoreServiceInfo MapServiceInfo(ContainerListResponse container, ContainerInspectResponse inspection)
    {
        var containerState = inspection.State;
        var labels = inspection.Config?.Labels ?? container.Labels ?? new Dictionary<string, string>();
        var networks = container.NetworkSettings?.Networks?.Keys
            ?? inspection.NetworkSettings?.Networks?.Keys
            ?? [];

        return new CoreServiceInfo
        {
            Name = GetLabelValue(labels, ComposeServiceLabel)
                ?? GetPrimaryContainerName(container),
            ContainerId = container.ID,
            Image = container.Image ?? inspection.Config?.Image ?? string.Empty,
            Status = container.Status ?? containerState?.Status ?? string.Empty,
            Health = MapHealthStatus(containerState),
            Ports = MapPorts(container.Ports),
            Networks = networks
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            RestartCount = ToInt(inspection.RestartCount),
            Uptime = BuildUptime(containerState),
            LastStarted = ParseDateTimeOffset(containerState?.StartedAt),
            LastExitCode = containerState is null ? null : ToNullableInt(containerState.ExitCode),
            DependsOn = SplitDependsOn(labels)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }

    private static string GetStackIdentity(ContainerListResponse container)
    {
        var projectName = GetLabelValue(container.Labels, ComposeProjectLabel);
        return !string.IsNullOrWhiteSpace(projectName)
            ? projectName
            : GetPrimaryContainerName(container);
    }

    private static bool IsStandaloneContainer(ContainerListResponse container) =>
        string.IsNullOrWhiteSpace(GetLabelValue(container.Labels, ComposeProjectLabel));

    private static string GetPrimaryContainerName(ContainerListResponse container)
    {
        var name = container.Names?.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(name))
        {
            return name.Trim('/');
        }

        return container.ID[..Math.Min(12, container.ID.Length)];
    }

    private static string? GetLabelValue(IDictionary<string, string>? labels, string key)
    {
        if (labels is null)
        {
            return null;
        }

        return labels.TryGetValue(key, out var value) ? value : null;
    }

    private static IEnumerable<string> SplitLabel(IDictionary<string, string>? labels, string key)
    {
        var value = GetLabelValue(labels, key);
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        return value
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static IReadOnlyCollection<string> SplitDependsOn(IDictionary<string, string>? labels)
    {
        var raw = GetLabelValue(labels, ComposeDependsOnLabel);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Split(':', 2, StringSplitOptions.TrimEntries)[0])
            .Where(entry => !string.IsNullOrWhiteSpace(entry))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<string> MapPorts(IList<Port>? ports)
    {
        if (ports is null || ports.Count == 0)
        {
            return [];
        }

        return ports
            .Select(port => port.PublicPort > 0
                ? $"{port.IP}:{port.PublicPort}->{port.PrivatePort}/{port.Type}"
                : $"{port.PrivatePort}/{port.Type}")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(port => port, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static HealthStatus MapHealthStatus(ContainerState? state)
    {
        if (state is null)
        {
            return HealthStatus.Unknown;
        }

        if (state.Restarting)
        {
            return HealthStatus.Restarting;
        }

        var healthStatus = state.Health?.Status;
        if (!string.IsNullOrWhiteSpace(healthStatus))
        {
            return healthStatus.ToLowerInvariant() switch
            {
                "healthy" => HealthStatus.Healthy,
                "unhealthy" => HealthStatus.Unhealthy,
                "starting" => HealthStatus.Starting,
                _ => HealthStatus.Unknown,
            };
        }

        if (state.Running)
        {
            return HealthStatus.NoHealthcheck;
        }

        if (string.Equals(state.Status, "exited", StringComparison.OrdinalIgnoreCase) || state.ExitCode != 0)
        {
            return HealthStatus.Exited;
        }

        return HealthStatus.Unknown;
    }

    private static string? BuildUptime(ContainerState? state)
    {
        var startedAt = ParseDateTimeOffset(state?.StartedAt);
        if (startedAt is null)
        {
            return null;
        }

        var endTime = state?.Running == true
            ? DateTimeOffset.UtcNow
            : ParseDateTimeOffset(state?.FinishedAt) ?? DateTimeOffset.UtcNow;

        if (endTime <= startedAt.Value)
        {
            return null;
        }

        return FormatDuration(endTime - startedAt.Value);
    }

    private static DateTimeOffset? ParseDateTimeOffset(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? parsed
            : null;
    }

    private static string? BuildDiskUsageSummary(
        IReadOnlyCollection<ImagesListResponse> images,
        IReadOnlyCollection<VolumeResponse>? volumes)
    {
        var imageBytes = images.Sum(image => image.Size);
        var volumeBytes = volumes?.Sum(volume => volume.UsageData?.Size ?? 0) ?? 0;
        if (imageBytes == 0 && volumeBytes == 0)
        {
            return null;
        }

        return $"images={FormatBytes(imageBytes)}, volumes={FormatBytes(volumeBytes)}";
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalDays >= 1)
        {
            return $"{(int)duration.TotalDays}d {duration.Hours}h";
        }

        if (duration.TotalHours >= 1)
        {
            return $"{(int)duration.TotalHours}h {duration.Minutes}m";
        }

        if (duration.TotalMinutes >= 1)
        {
            return $"{(int)duration.TotalMinutes}m {duration.Seconds}s";
        }

        return $"{Math.Max(0, duration.Seconds)}s";
    }

    private static string FormatBytes(long bytes)
    {
        string[] suffixes = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var suffixIndex = 0;

        while (value >= 1024 && suffixIndex < suffixes.Length - 1)
        {
            value /= 1024;
            suffixIndex++;
        }

        return $"{value:0.##} {suffixes[suffixIndex]}";
    }

    private static int ToInt(long value) => value > int.MaxValue ? int.MaxValue : (int)value;

    private static int? ToNullableInt(long value) => value > int.MaxValue ? int.MaxValue : (int)value;

    private static string ClassifyServiceHealth(CoreServiceInfo service)
    {
        if (service.Health is HealthStatus.Restarting || service.RestartCount >= 3)
        {
            return "crash-looping";
        }

        return service.Health switch
        {
            HealthStatus.Healthy => "healthy",
            HealthStatus.Unhealthy or HealthStatus.Exited => "unhealthy",
            HealthStatus.Starting => "degraded",
            HealthStatus.NoHealthcheck => "partially-available",
            _ => "unknown",
        };
    }

    private static string? InterpretHttpResponse(int statusCode, string? reasonPhrase, string body, string? originHeader)
    {
        if (statusCode is >= 200 and < 300)
        {
            return "Application responded successfully.";
        }

        if (body.Contains("invalid origin", StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrWhiteSpace(originHeader)
                && body.Contains("origin", StringComparison.OrdinalIgnoreCase)))
        {
            return "Application may be rejecting the supplied Origin header or configured base URL.";
        }

        if (statusCode is 401 or 403)
        {
            return "Application is reachable but requires authentication or rejects the request by policy.";
        }

        if (statusCode == 404)
        {
            return "Endpoint is reachable but the requested route was not found.";
        }

        if (statusCode is >= 300 and < 400)
        {
            return "Application returned a redirect; verify base URL and reverse-proxy configuration.";
        }

        if (statusCode is >= 500)
        {
            return "Application reached an internal error or an upstream dependency failed.";
        }

        return $"HTTP {statusCode} {reasonPhrase}".Trim();
    }

    private async Task<string?> TryGetComposeVersionAsync(CancellationToken ct)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "docker",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("compose");
        startInfo.ArgumentList.Add("version");
        startInfo.ArgumentList.Add("--short");

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            var stdout = (await stdoutTask).Trim();
            _ = await stderrTask;

            return process.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout)
                ? stdout
                : null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Unable to determine docker compose version");
            return null;
        }
    }

    private async Task<(IPAddress? Address, string Detail)> ResolveTargetAddressAsync(
        string targetHost,
        IReadOnlyCollection<string> sourceNetworks,
        CancellationToken ct)
    {
        if (IPAddress.TryParse(targetHost, out var parsedAddress))
        {
            return (parsedAddress, "Target host is already an IP address.");
        }

        var containers = await _client.Containers.ListContainersAsync(
            new ContainersListParameters { All = true },
            ct);

        foreach (var container in containers)
        {
            var labels = container.Labels ?? new Dictionary<string, string>();
            var primaryName = GetPrimaryContainerName(container);
            var serviceName = GetLabelValue(labels, ComposeServiceLabel);
            var networks = container.NetworkSettings?.Networks ?? new Dictionary<string, EndpointSettings>();

            var networkMatch = networks.FirstOrDefault(network =>
                sourceNetworks.Contains(network.Key)
                && (string.Equals(serviceName, targetHost, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(primaryName, targetHost, StringComparison.OrdinalIgnoreCase)
                    || (network.Value.Aliases?.Any(alias => string.Equals(alias, targetHost, StringComparison.OrdinalIgnoreCase)) ?? false)));

            if (!string.IsNullOrWhiteSpace(networkMatch.Key)
                && IPAddress.TryParse(networkMatch.Value.IPAddress, out var networkAddress))
            {
                return (networkAddress, $"Resolved '{targetHost}' via shared Docker network '{networkMatch.Key}'.");
            }
        }

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(targetHost);
            var address = addresses.FirstOrDefault();
            return address is null
                ? (null, $"DNS resolution for '{targetHost}' returned no addresses.")
                : (address, $"Resolved '{targetHost}' using host DNS.");
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "DNS resolution failed for target host {TargetHost}", targetHost);
            return (null, $"Failed to resolve '{targetHost}': {ex.Message}");
        }
    }

    private static string ResolveSourceServiceName(ContainerInspectResponse inspection)
    {
        var labels = inspection.Config?.Labels;
        return GetLabelValue(labels, ComposeServiceLabel)
            ?? inspection.Name?.Trim('/')
            ?? inspection.ID[..Math.Min(12, inspection.ID.Length)];
    }

    private static List<string> BuildComposeArguments(StackInfo? stack, string projectName, string serviceName)
    {
        var arguments = new List<string> { "compose" };

        foreach (var composeFile in stack?.ComposeFiles ?? [])
        {
            arguments.Add("-f");
            arguments.Add(composeFile);
        }

        if (!string.IsNullOrWhiteSpace(projectName))
        {
            arguments.Add("-p");
            arguments.Add(projectName);
        }

        arguments.Add("up");
        arguments.Add("-d");
        arguments.Add("--no-deps");
        arguments.Add("--force-recreate");
        arguments.Add(serviceName);

        return arguments;
    }

    private static string ResolveComposeWorkingDirectory(StackInfo? stack)
    {
        if (!string.IsNullOrWhiteSpace(stack?.WorkingDir))
        {
            return stack.WorkingDir!;
        }

        var composeFile = stack?.ComposeFiles.FirstOrDefault() ?? stack?.ComposeFile;
        if (!string.IsNullOrWhiteSpace(composeFile))
        {
            var directory = Path.GetDirectoryName(composeFile);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                return directory;
            }
        }

        return Directory.GetCurrentDirectory();
    }

    private static string BuildRecreateValidationSummary(
        CoreServiceInfo previousService,
        CoreServiceInfo? refreshedService,
        string stdout,
        string stderr)
    {
        var builder = new StringBuilder();
        builder.Append($"Service previously reported '{previousService.Status}'. ");

        if (refreshedService is not null)
        {
            builder.Append($"Service now reports '{refreshedService.Status}' with health '{refreshedService.Health}'.");
        }
        else
        {
            builder.Append("Service state could not be refreshed after recreate.");
        }

        var output = string.Join(" | ", new[] { stdout, stderr }.Where(value => !string.IsNullOrWhiteSpace(value)));
        if (!string.IsNullOrWhiteSpace(output))
        {
            builder.Append(' ');
            builder.Append(output[..Math.Min(output.Length, 240)]);
        }

        return builder.ToString();
    }

    private static HealthStatus DetermineOverallHealth(IReadOnlyCollection<CoreServiceInfo> services)
    {
        if (services.Count == 0)
        {
            return HealthStatus.Unknown;
        }

        if (services.Any(service => service.Health is HealthStatus.Unhealthy or HealthStatus.Exited or HealthStatus.Restarting))
        {
            return HealthStatus.Unhealthy;
        }

        if (services.Any(service => service.Health == HealthStatus.Starting))
        {
            return HealthStatus.Starting;
        }

        if (services.All(service => service.Health == HealthStatus.Unknown))
        {
            return HealthStatus.Unknown;
        }

        return HealthStatus.Healthy;
    }

    private static List<HealthIssue> BuildHealthIssues(IReadOnlyCollection<CoreServiceInfo> services)
    {
        var issues = new List<HealthIssue>();

        foreach (var service in services)
        {
            switch (service.Health)
            {
                case HealthStatus.Unhealthy:
                    issues.Add(CreateIssue(service.Name, Severity.Critical, "Health check is failing"));
                    break;
                case HealthStatus.Restarting:
                    issues.Add(CreateIssue(service.Name, Severity.Error, "Container is restarting"));
                    break;
                case HealthStatus.Exited:
                    issues.Add(CreateIssue(
                        service.Name,
                        Severity.Error,
                        service.LastExitCode is { } exitCode
                            ? $"Container exited with code {exitCode}"
                            : "Container is not running"));
                    break;
                case HealthStatus.Starting:
                    issues.Add(CreateIssue(service.Name, Severity.Warning, "Container is still starting"));
                    break;
                case HealthStatus.NoHealthcheck:
                    issues.Add(CreateIssue(service.Name, Severity.Info, "No healthcheck configured"));
                    break;
            }

            if (service.RestartCount > 0)
            {
                issues.Add(CreateIssue(
                    service.Name,
                    service.RestartCount >= 3 ? Severity.Warning : Severity.Info,
                    $"Container restarted {service.RestartCount} time(s)"));
            }
        }

        return issues;
    }

    private static bool IsLikelyFailingService(CoreServiceInfo service) =>
        service.Health is HealthStatus.Unhealthy or HealthStatus.Exited or HealthStatus.Restarting
        || service.RestartCount > 0;

    private static HealthIssue CreateIssue(string service, Severity severity, string message) =>
        new()
        {
            Service = service,
            Severity = severity,
            Message = message,
        };
}
