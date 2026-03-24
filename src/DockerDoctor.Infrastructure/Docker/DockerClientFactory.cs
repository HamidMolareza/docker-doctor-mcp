using Docker.DotNet;

namespace DockerDoctor.Infrastructure.Docker;

/// <summary>
/// Creates and configures <see cref="DockerClient"/> instances.
/// Uses the default local Docker socket by default.
/// </summary>
public static class DockerClientFactory
{
    public static DockerClient Create(Uri? endpoint = null)
    {
        endpoint ??= GetDefaultEndpoint();
        return new DockerClientConfiguration(endpoint).CreateClient();
    }

    private static Uri GetDefaultEndpoint()
    {
        if (OperatingSystem.IsWindows())
            return new Uri("npipe://./pipe/docker_engine");

        return new Uri("unix:///var/run/docker.sock");
    }
}
