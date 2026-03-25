namespace DockerDoctor.Core.Enums;

/// <summary>
/// Result of a connectivity check between two services.
/// </summary>
public enum ConnectivityStatus
{
    Reachable,
    DnsFailure,
    TcpRefused,
    TcpTimeout,
    HostUnreachable,
    HttpError,
    Unknown
}
