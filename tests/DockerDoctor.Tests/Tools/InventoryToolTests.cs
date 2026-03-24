using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Infrastructure.Security;
using DockerDoctor.Mcp.Middleware;
using DockerDoctor.Mcp.Tools;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace DockerDoctor.Tests.Tools;

public class InventoryToolTests
{
    private static DockerDoctorResponseFactory CreateResponseFactory()
    {
        var middleware = new SecretRedactionMiddleware(
            new SecretRedactor(),
            NullLogger<SecretRedactionMiddleware>.Instance);

        return new DockerDoctorResponseFactory(middleware);
    }

    [Fact]
    public async Task DockerHostSummaryTool_ReturnsWrappedHostSummary()
    {
        var docker = new Mock<IDockerAccessLayer>();
        var responses = CreateResponseFactory();
        var expected = new HostSummary
        {
            DockerVersion = "28.0.0",
            Os = "Docker Desktop",
            Architecture = "x86_64",
            TotalContainers = 3,
            RunningContainers = 2,
            StoppedContainers = 1,
            RestartingContainers = 0,
            TotalImages = 5,
            NetworkCount = 2,
            VolumeCount = 4,
            Networks = ["bridge", "app_default"],
        };

        docker.Setup(access => access.GetHostSummaryAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var tool = new DockerHostSummaryTool();

        var response = await tool.ExecuteAsync(responses, docker.Object, CancellationToken.None);

        response.Tool.Should().Be("docker_host_summary");
        response.Data.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task StackDiscoverTool_ReturnsStacksFromAccessLayer()
    {
        var docker = new Mock<IDockerAccessLayer>();
        var responses = CreateResponseFactory();
        var expected = new List<StackInfo>
        {
            new()
            {
                ProjectName = "demo",
                ComposeFiles = ["docker-compose.yml"],
                Services =
                [
                    new ServiceInfo
                    {
                        Name = "api",
                        Image = "demo-api:latest",
                        Health = HealthStatus.Healthy,
                    },
                ],
                Networks = ["demo_default"],
            },
        };

        docker.Setup(access => access.DiscoverStacksAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var tool = new StackDiscoverTool();

        var response = await tool.ExecuteAsync(responses, docker.Object, "demo", CancellationToken.None);

        response.Tool.Should().Be("stack_discover");
        response.Data.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task StackHealthSummaryTool_ReturnsHealthSummary()
    {
        var docker = new Mock<IDockerAccessLayer>();
        var responses = CreateResponseFactory();
        var expected = new HealthSummary
        {
            OverallStatus = HealthStatus.Unhealthy,
            Services =
            [
                new ServiceHealthEntry
                {
                    Name = "db",
                    Status = HealthStatus.Unhealthy,
                    RestartCount = 2,
                    ExitCode = 1,
                },
            ],
            Issues =
            [
                new HealthIssue
                {
                    Service = "db",
                    Severity = Severity.Error,
                    Message = "Container exited with code 1",
                },
            ],
            SuspectedFailingServices = ["db"],
            TopHealthBlockers = ["Container exited with code 1"],
        };

        docker.Setup(access => access.GetHealthSummaryAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var tool = new StackHealthSummaryTool();

        var response = await tool.ExecuteAsync(responses, docker.Object, "demo", CancellationToken.None);

        response.Tool.Should().Be("stack_health_summary");
        response.Data.Should().BeEquivalentTo(expected);
    }
}
