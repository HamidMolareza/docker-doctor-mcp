using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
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
        var findings = new List<string>();
        var recommendations = new List<string>();

        if (service.Ports.Count == 0)
        {
            findings.Add("Nginx service has no published ports.");
            recommendations.Add("Verify ingress reaches the container through a shared Docker network or reverse proxy.");
        }

        if (service.Health is HealthStatus.Unhealthy or HealthStatus.Restarting)
        {
            findings.Add($"Nginx service is {service.Health}.");
            recommendations.Add("Inspect proxy configuration and upstream reachability.");
        }

        if (service.Health == HealthStatus.NoHealthcheck)
        {
            findings.Add("No healthcheck configured for Nginx.");
            recommendations.Add("Add an HTTP healthcheck against a lightweight endpoint.");
        }

        if (findings.Count == 0)
        {
            findings.Add("Nginx image detected with no obvious proxy-level warning signs.");
            recommendations.Add("If traffic still fails, validate host headers, origins, and upstream service names.");
        }

        return Task.FromResult(new AdapterInsight
        {
            AdapterName = Name,
            Summary = "Nginx-oriented heuristics based on exposed ports and container health.",
            Findings = findings,
            Recommendations = recommendations,
        });
    }
}
