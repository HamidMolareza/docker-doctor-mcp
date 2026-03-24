using DockerDoctor.Core.Models;

namespace DockerDoctor.Core.Abstractions;

/// <summary>
/// Domain-specific adapter that provides deeper insights for known
/// service types (e.g., Postgres, Nginx, Redis).
/// Implementations are discovered at startup via assembly scanning.
/// </summary>
public interface IDomainAdapter
{
    /// <summary>Display name (e.g., "postgres", "nginx", "redis").</summary>
    string Name { get; }

    /// <summary>Returns true if this adapter can handle the given service.</summary>
    bool CanHandle(ServiceInfo service);

    /// <summary>Produce domain-specific diagnostics for the service.</summary>
    Task<AdapterInsight> AnalyzeAsync(ServiceInfo service, CancellationToken ct = default);
}

/// <summary>
/// Domain-specific diagnostic insight produced by an <see cref="IDomainAdapter"/>.
/// </summary>
public class AdapterInsight
{
    public string AdapterName { get; init; } = "";
    public string Summary { get; init; } = "";
    public List<string> Findings { get; init; } = [];
    public List<string> Recommendations { get; init; } = [];
}
