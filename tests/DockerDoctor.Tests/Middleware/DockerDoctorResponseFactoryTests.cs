using DockerDoctor.Mcp.Middleware;
using FluentAssertions;
using Microsoft.Extensions.Logging;

namespace DockerDoctor.Tests.Middleware;

public sealed class DockerDoctorResponseFactoryTests
{
    [Fact]
    public void Success_RedactsSecretsAndAddsMetadata()
    {
        var factory = TestResponseFactory.Create();

        var response = factory.Success(
            "test_tool",
            new Dictionary<string, string> { ["connection_string"] = "password=super-secret" },
            durationMs: 42,
            evidence: ["token=abc123"],
            suggestions: ["rotate password=super-secret"],
            rawEquivalentTokens: 120);

        response.Success.Should().BeTrue();
        response.Data.Should().ContainKey("connection_string");
        response.Data!["connection_string"].Should().Contain("REDACTED");
        response.Evidence.Single().Should().Contain("REDACTED");
        response.Suggestions.Single().Should().Contain("REDACTED");
        response.Metadata.Should().NotBeNull();
        response.Metadata!.DurationMs.Should().Be(42);
        response.Metadata.RawEquivalentTokens.Should().Be(120);
    }

    [Fact]
    public void Success_WritesAuditEntry_WhenAuditLogPathConfigured()
    {
        var auditLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-audit-{Guid.NewGuid():N}.jsonl");
        var factory = TestResponseFactory.Create(auditLogPath);

        try
        {
            _ = factory.Success(
                "test_tool",
                new { ok = true },
                durationMs: 5,
                rawEquivalentTokens: 25);

            var contents = File.ReadAllText(auditLogPath);
            contents.Should().Contain("\"event_type\":\"tool_response\"");
            contents.Should().Contain("\"tool\":\"test_tool\"");
            contents.Should().Contain("\"success\":true");
        }
        finally
        {
            if (File.Exists(auditLogPath))
            {
                File.Delete(auditLogPath);
            }
        }
    }

    [Fact]
    public void ErrorFileLoggerProvider_WritesWarningAndErrorEntries()
    {
        var errorLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-error-{Guid.NewGuid():N}.jsonl");

        try
        {
            using var loggerFactory = LoggerFactory.Create(builder =>
            {
                builder.AddProvider(new DockerDoctor.Mcp.Logging.ErrorFileLoggerProvider(errorLogPath));
            });

            var logger = loggerFactory.CreateLogger("test");
            logger.LogWarning("warning message");
            logger.LogError(new InvalidOperationException("boom"), "error message");

            var contents = File.ReadAllText(errorLogPath);
            contents.Should().Contain("\"level\":\"Warning\"");
            contents.Should().Contain("\"message\":\"warning message\"");
            contents.Should().Contain("\"level\":\"Error\"");
            contents.Should().Contain("\"exception_message\":\"boom\"");
        }
        finally
        {
            if (File.Exists(errorLogPath))
            {
                File.Delete(errorLogPath);
            }
        }
    }
}
