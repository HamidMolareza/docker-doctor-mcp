using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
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
        var findings = new List<string>();
        var recommendations = new List<string>();

        if (service.Health is HealthStatus.Unhealthy or HealthStatus.Exited or HealthStatus.Restarting)
        {
            findings.Add($"Redis service is {service.Health}.");
            recommendations.Add("Review persistence settings and recent Redis log output.");
        }

        if (service.Health == HealthStatus.NoHealthcheck)
        {
            findings.Add("No healthcheck configured for Redis.");
            recommendations.Add("Add a `redis-cli ping` healthcheck to detect readiness issues.");
        }

        if (service.RestartCount > 0)
        {
            findings.Add($"Redis restarted {service.RestartCount} time(s).");
            recommendations.Add("Check for memory pressure and invalid persistence configuration.");
        }

        if (findings.Count == 0)
        {
            findings.Add("Redis image detected with no obvious cache-specific warnings.");
            recommendations.Add("If clients fail intermittently, inspect eviction policy and connection saturation.");
        }

        return Task.FromResult(new AdapterInsight
        {
            AdapterName = Name,
            Summary = "Redis-oriented heuristics based on health and restart behavior.",
            Findings = findings,
            Recommendations = recommendations,
        });
    }
}
