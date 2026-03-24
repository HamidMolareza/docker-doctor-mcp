using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;

namespace DockerDoctor.Infrastructure.Adapters;

/// <summary>
/// Domain adapter for PostgreSQL services.
/// Detects Postgres containers by image name and provides database-specific diagnostics.
/// </summary>
public class PostgresAdapter : IDomainAdapter
{
    public string Name => "postgres";

    public bool CanHandle(ServiceInfo service) =>
        service.Image.Contains("postgres", StringComparison.OrdinalIgnoreCase);

    public Task<AdapterInsight> AnalyzeAsync(ServiceInfo service, CancellationToken ct = default)
    {
        var findings = new List<string>();
        var recommendations = new List<string>();

        if (service.Health is HealthStatus.Unhealthy or HealthStatus.Exited or HealthStatus.Restarting)
        {
            findings.Add($"Postgres service is {service.Health}.");
            recommendations.Add("Check database startup logs and verify storage permissions.");
        }

        if (service.Ports.Count == 0)
        {
            findings.Add("No published ports detected for PostgreSQL.");
            recommendations.Add("Confirm dependent services share the same Docker network.");
        }

        if (service.Health == HealthStatus.NoHealthcheck)
        {
            findings.Add("No healthcheck configured for PostgreSQL.");
            recommendations.Add("Add a `pg_isready`-based healthcheck for readiness validation.");
        }

        if (findings.Count == 0)
        {
            findings.Add("PostgreSQL image detected with no obvious runtime red flags.");
            recommendations.Add("If clients still fail, inspect authentication and connection limits.");
        }

        return Task.FromResult(new AdapterInsight
        {
            AdapterName = Name,
            Summary = "PostgreSQL-oriented heuristics based on image, ports, and health state.",
            Findings = findings,
            Recommendations = recommendations,
        });
    }
}
