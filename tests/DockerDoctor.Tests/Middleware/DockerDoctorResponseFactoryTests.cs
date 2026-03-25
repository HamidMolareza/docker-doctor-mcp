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
    public void Success_ClampsTokenSavingsPercentAtZero()
    {
        var factory = TestResponseFactory.Create();

        var response = factory.Success(
            "test_tool",
            new { payload = new string('x', 200) },
            durationMs: 10,
            rawEquivalentTokens: 10);

        response.Metadata.Should().NotBeNull();
        response.Metadata!.TokenSavingsPercent.Should().Be(0);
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
    public void Success_WritesExpandedAuditEntry_InDebugMode()
    {
        var auditLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-audit-debug-{Guid.NewGuid():N}.jsonl");
        var factory = TestResponseFactory.Create(auditLogPath, debugMode: true);

        try
        {
            _ = factory.Success(
                "test_tool",
                new Dictionary<string, string> { ["status"] = "ok" },
                durationMs: 7,
                evidence: ["debug evidence"],
                suggestions: ["debug suggestion"],
                rawEquivalentTokens: 40);

            var contents = File.ReadAllText(auditLogPath);
            contents.Should().Contain("\"debug_mode\":true");
            contents.Should().Contain("\"data\":{\"status\":\"ok\"}");
            contents.Should().Contain("\"evidence\":[\"debug evidence\"]");
            contents.Should().Contain("\"suggestions\":[\"debug suggestion\"]");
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
    public void ErrorFileLoggerProvider_WritesOnlyErrorEntries()
    {
        var errorLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-error-{Guid.NewGuid():N}.jsonl");

        try
        {
            using var loggerFactory = LoggerFactory.Create(builder =>
            {
                builder.ClearProviders();
                builder.AddProvider(new DockerDoctor.Mcp.Logging.ErrorFileLoggerProvider(errorLogPath));
            });

            var logger = loggerFactory.CreateLogger("test");
            logger.LogWarning("warning message");
            logger.LogError(new InvalidOperationException("boom"), "error message");

            var contents = File.ReadAllText(errorLogPath);
            contents.Should().Contain("\"level\":\"Error\"");
            contents.Should().Contain("\"message\":\"error message\"");
            contents.Should().Contain("\"exception_message\":\"boom\"");
            contents.Should().NotContain("warning message");
        }
        finally
        {
            if (File.Exists(errorLogPath))
            {
                File.Delete(errorLogPath);
            }
        }
    }

    [Fact]
    public void ErrorFileLoggerProvider_DoesNotWriteDebugEntries()
    {
        var errorLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-error-debug-{Guid.NewGuid():N}.jsonl");

        try
        {
            using var loggerFactory = LoggerFactory.Create(builder =>
            {
                builder.ClearProviders();
                builder.SetMinimumLevel(LogLevel.Debug);
                builder.AddProvider(new DockerDoctor.Mcp.Logging.ErrorFileLoggerProvider(errorLogPath));
            });

            var logger = loggerFactory.CreateLogger("test");
            logger.LogDebug("debug message");
            logger.LogError("error message");

            var contents = File.ReadAllText(errorLogPath);
            contents.Should().Contain("\"level\":\"Error\"");
            contents.Should().Contain("\"message\":\"error message\"");
            contents.Should().NotContain("debug message");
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
