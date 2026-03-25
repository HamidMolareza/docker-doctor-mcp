using DockerDoctor.Infrastructure.Security;
using DockerDoctor.Mcp.Logging;
using DockerDoctor.Mcp.Middleware;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockerDoctor.Tests;

internal static class TestResponseFactory
{
    public static DockerDoctorResponseFactory Create(string? auditLogPath = null, bool debugMode = false)
    {
        var auditLogWriter = new AuditLogWriter(new DockerDoctorLogOptions
        {
            AuditLogPath = auditLogPath,
            DebugMode = debugMode,
        });
        var middleware = new SecretRedactionMiddleware(
            new SecretRedactor(),
            NullLogger<SecretRedactionMiddleware>.Instance,
            auditLogWriter);

        return new DockerDoctorResponseFactory(middleware, auditLogWriter);
    }
}
