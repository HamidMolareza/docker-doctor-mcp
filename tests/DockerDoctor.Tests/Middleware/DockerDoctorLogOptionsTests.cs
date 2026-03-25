using DockerDoctor.Mcp.Logging;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace DockerDoctor.Tests.Middleware;

public sealed class DockerDoctorLogOptionsTests
{
    [Fact]
    public void FromConfiguration_ReadsDebugModeFromConfigSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DockerDoctor:Logging:AuditLogPath"] = "/tmp/audit.jsonl",
                ["DockerDoctor:Logging:ErrorLogPath"] = "/tmp/error.jsonl",
                ["DockerDoctor:Logging:DebugMode"] = "true",
            })
            .Build();

        var options = DockerDoctorLogOptions.FromConfiguration(configuration);

        options.AuditLogPath.Should().Be("/tmp/audit.jsonl");
        options.ErrorLogPath.Should().Be("/tmp/error.jsonl");
        options.DebugMode.Should().BeTrue();
    }
}
