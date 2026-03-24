using DockerDoctor.Infrastructure.Security;
using DockerDoctor.Mcp.Middleware;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockerDoctor.Tests;

internal static class TestResponseFactory
{
    public static DockerDoctorResponseFactory Create()
    {
        var middleware = new SecretRedactionMiddleware(
            new SecretRedactor(),
            NullLogger<SecretRedactionMiddleware>.Instance);

        return new DockerDoctorResponseFactory(middleware);
    }
}
