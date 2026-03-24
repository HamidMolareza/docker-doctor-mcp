using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Mcp.Tools;
using FluentAssertions;
using Moq;

namespace DockerDoctor.Tests.Tools;

public sealed class DiagnosticToolTests
{
    [Fact]
    public async Task StackRecentErrorsTool_ClustersRepeatedErrors()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "api",
                    ContainerId = "abc123",
                    Image = "demo-api",
                    Status = "running",
                    Health = HealthStatus.Healthy,
                },
            ]);

        docker.Setup(access => access.GetContainerLogsAsync("abc123", 200, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                "2026-03-25T10:00:00Z ERROR failed to connect to db after 5s",
                "2026-03-25T10:00:01Z ERROR failed to connect to db after 7s",
                "2026-03-25T10:00:02Z info request completed",
            ]);

        var tool = new StackRecentErrorsTool();

        var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, "demo", 200, CancellationToken.None);

        response.Data.Should().ContainSingle();
        response.Data![0].Service.Should().Be("api");
        response.Data[0].TotalErrorLines.Should().Be(2);
        response.Data[0].Clusters.Should().ContainSingle();
        response.Data[0].Clusters[0].Pattern.Should().Contain("failed to connect to db after <num>s");
    }

    [Fact]
    public async Task StackValidateTool_ReturnsBlockingAndWarningFindings()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "api",
                    ContainerId = "svc-api",
                    Image = "demo-api",
                    Status = "restarting",
                    Health = HealthStatus.Restarting,
                    Ports = ["0.0.0.0:8080->80/tcp"],
                    DependsOn = ["db"],
                },
                new ServiceInfo
                {
                    Name = "worker",
                    ContainerId = "svc-worker",
                    Image = "demo-worker",
                    Status = "running",
                    Health = HealthStatus.NoHealthcheck,
                    Ports = ["0.0.0.0:8080->8080/tcp"],
                },
            ]);

        var tool = new StackValidateTool();

        var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, "demo", CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Valid.Should().BeFalse();
        response.Data.Findings.Should().Contain(finding => finding.Rule == "service_health" && finding.Service == "api");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "missing_healthcheck" && finding.Service == "worker");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "missing_dependency" && finding.Service == "api");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "port_conflict");
    }
}
