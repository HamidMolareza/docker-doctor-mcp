using DockerDoctor.Core.Abstractions;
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
        // TODO: Check pg_isready, connection pool health, slow query logs
        throw new NotImplementedException();
    }
}
