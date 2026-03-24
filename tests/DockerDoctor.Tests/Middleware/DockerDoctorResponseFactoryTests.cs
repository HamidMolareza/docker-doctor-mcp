using DockerDoctor.Mcp.Middleware;
using FluentAssertions;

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
}
