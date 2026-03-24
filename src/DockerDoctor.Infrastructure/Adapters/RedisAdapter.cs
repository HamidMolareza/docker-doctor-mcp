using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;

namespace DockerDoctor.Infrastructure.Adapters;

/// <summary>
/// Domain adapter for Redis services.
/// Detects Redis containers and provides cache-specific diagnostics.
/// </summary>
public class RedisAdapter : IDomainAdapter
{
    public string Name => "redis";

    public bool CanHandle(ServiceInfo service) =>
        service.Image.Contains("redis", StringComparison.OrdinalIgnoreCase);

    public Task<AdapterInsight> AnalyzeAsync(ServiceInfo service, CancellationToken ct = default)
    {
        // TODO: Check memory usage, connected clients, persistence status
        throw new NotImplementedException();
    }
}
