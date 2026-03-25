using DockerDoctor.Mcp.Logging;
using FluentAssertions;
using Microsoft.Extensions.Logging;

namespace DockerDoctor.Tests.Middleware;

public sealed class ErrorFileLoggerProviderTests
{
    [Fact]
    public void Provider_WritesOnlyErrorAndCriticalEntries()
    {
        var path = Path.Combine(Path.GetTempPath(), $"docker-doctor-error-provider-{Guid.NewGuid():N}.jsonl");
        using var provider = new ErrorFileLoggerProvider(path);
        var logger = provider.CreateLogger("Tests.ErrorOnly");

        try
        {
            logger.LogDebug("debug noise");
            logger.LogInformation("info noise");
            logger.LogWarning("warning noise");
            logger.LogError("actual error happened");
            logger.LogCritical("fatal issue happened");

            var contents = File.ReadAllText(path);
            contents.Should().Contain("actual error happened");
            contents.Should().Contain("fatal issue happened");
            contents.Should().NotContain("debug noise");
            contents.Should().NotContain("info noise");
            contents.Should().NotContain("warning noise");
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
