using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Models;

namespace DockerDoctor.Infrastructure.Adapters;

/// <summary>
/// Domain adapter for Nginx services.
/// Detects Nginx containers and provides proxy/upstream diagnostics.
/// </summary>
public class NginxAdapter : IDomainAdapter
{
    public string Name => "nginx";

    public bool CanHandle(ServiceInfo service) =>
        service.Image.Contains("nginx", StringComparison.OrdinalIgnoreCase);

    public Task<AdapterInsight> AnalyzeAsync(ServiceInfo service, CancellationToken ct = default)
    {
        // TODO: Validate config syntax, detect upstream failures
        throw new NotImplementedException();
    }
}
