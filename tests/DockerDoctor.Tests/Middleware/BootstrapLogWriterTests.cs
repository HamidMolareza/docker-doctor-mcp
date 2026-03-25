using DockerDoctor.Mcp.Logging;
using FluentAssertions;

namespace DockerDoctor.Tests.Middleware;

public sealed class BootstrapLogWriterTests
{
    [Fact]
    public void WriteLifecycle_WritesAuditEntry_Only()
    {
        var auditLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-bootstrap-audit-{Guid.NewGuid():N}.jsonl");
        var errorLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-bootstrap-error-{Guid.NewGuid():N}.jsonl");
        var writer = new BootstrapLogWriter(new DockerDoctorLogOptions
        {
            AuditLogPath = auditLogPath,
            ErrorLogPath = errorLogPath,
            DebugMode = true,
        });

        try
        {
            writer.WriteLifecycle("builder_created", new { ok = true });

            File.ReadAllText(auditLogPath).Should().Contain("\"event_type\":\"startup_lifecycle\"");
            File.ReadAllText(auditLogPath).Should().Contain("\"phase\":\"builder_created\"");
            File.Exists(errorLogPath).Should().BeFalse();
        }
        finally
        {
            if (File.Exists(auditLogPath))
            {
                File.Delete(auditLogPath);
            }

            if (File.Exists(errorLogPath))
            {
                File.Delete(errorLogPath);
            }
        }
    }

    [Fact]
    public void WriteFailure_WritesFailureEntry()
    {
        var errorLogPath = Path.Combine(Path.GetTempPath(), $"docker-doctor-bootstrap-failure-{Guid.NewGuid():N}.jsonl");
        var writer = new BootstrapLogWriter(new DockerDoctorLogOptions
        {
            ErrorLogPath = errorLogPath,
        });

        try
        {
            writer.WriteFailure("build_host", new InvalidOperationException("broken startup"), new { stage = "composition" });

            var contents = File.ReadAllText(errorLogPath);
            contents.Should().Contain("\"event_type\":\"startup_failure\"");
            contents.Should().Contain("\"phase\":\"build_host\"");
            contents.Should().Contain("\"summary\":");
            contents.Should().Contain("InvalidOperationException: broken startup");
            contents.Should().Contain("\"detail\":\"{ stage = composition }\"");
            contents.Should().Contain("\"exception_message\":\"broken startup\"");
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
