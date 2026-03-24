namespace DockerDoctor.Core.Enums;

/// <summary>
/// Health status for a container or service.
/// </summary>
public enum HealthStatus
{
    Healthy,
    Unhealthy,
    Starting,
    NoHealthcheck,
    Exited,
    Restarting,
    Unknown
}
