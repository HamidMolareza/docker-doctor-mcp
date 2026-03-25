using DockerDoctor.Core.Abstractions;
using DockerDoctor.Core.Enums;
using DockerDoctor.Core.Models;
using DockerDoctor.Infrastructure.Docker;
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
                    Name = "db",
                    ContainerId = "svc-db",
                    Image = "postgres:16",
                    Status = "running",
                    Health = HealthStatus.Healthy,
                    Ports = ["5432/tcp"],
                    Networks = ["demo_default"],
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

        docker.Setup(access => access.GetContainerLogsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["2026-03-25T10:00:00Z ERROR connection refused"]);
        docker.Setup(access => access.CheckConnectivityAsync("svc-api", "db", 5432, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConnectivityResult
            {
                SourceService = "api",
                TargetService = "db",
                TargetPort = 5432,
                Status = ConnectivityStatus.TcpRefused,
            });
        docker.Setup(access => access.HttpProbeAsync("http://localhost:8080/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "api",
                Method = "GET",
                Url = "http://localhost:8080/",
                Error = "Connection refused",
            });

        var tool = new StackValidateTool();

        var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, "demo", CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Valid.Should().BeFalse();
        response.Data.Findings.Should().Contain(finding => finding.Rule == "service_health" && finding.Service == "api");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "missing_healthcheck" && finding.Service == "worker");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "dependency_connectivity" && finding.Service == "api");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "port_conflict");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "recent_errors" && finding.Service == "api");
        response.Data.Findings.Should().Contain(finding => finding.Rule == "http_probe");
    }

    [Fact]
    public async Task StackValidateTool_ProbesCustomPublishedPortForHttpApp()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "app",
                    ContainerId = "svc-app",
                    Image = "joplin/server:latest",
                    Status = "running",
                    Health = HealthStatus.Healthy,
                    Ports = ["0.0.0.0:22300->22300/tcp"],
                },
            ]);
        docker.Setup(access => access.GetContainerLogsAsync("svc-app", 80, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        docker.Setup(access => access.HttpProbeAsync("http://localhost:22300/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "app",
                Method = "GET",
                Url = "http://localhost:22300/",
                StatusCode = 200,
                Interpretation = "Application responded successfully.",
            });

        var response = await new StackValidateTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "joplin",
            CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Findings.Should().NotContain(finding => finding.Rule == "http_probe");
        docker.Verify(access => access.HttpProbeAsync("http://localhost:22300/", "GET", null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StackValidateTool_IgnoresLoopbackOriginProbeArtifactsInRecentErrors()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "app",
                    ContainerId = "svc-app",
                    Image = "joplin/server:latest",
                    Status = "running",
                    Health = HealthStatus.Healthy,
                    Ports = ["0.0.0.0:22300->22300/tcp"],
                },
            ]);
        docker.Setup(access => access.GetContainerLogsAsync("svc-app", 80, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                "03:00:16 1|app | 2026-03-25 03:00:16: [error] App: 404: GET /: ::ffff:172.18.0.1: Invalid origin: http://localhost:22300",
                "03:00:17 1|app | 2026-03-25 03:00:17: [error] App: 404: GET /: ::ffff:172.18.0.1: Invalid origin: http://localhost:22300",
            ]);
        docker.Setup(access => access.HttpProbeAsync("http://localhost:22300/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "app",
                Method = "GET",
                Url = "http://localhost:22300/",
                StatusCode = 404,
                Error = "HTTP 404 Not Found",
                BodyPreview = "Invalid origin: http://localhost:22300",
                Interpretation = "Application may be rejecting the supplied Origin header or configured base URL.",
            });

        var response = await new StackValidateTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "joplin",
            CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Findings.Should().ContainSingle(finding => finding.Rule == "http_probe");
        response.Data.Findings.Should().NotContain(finding => finding.Rule == "recent_errors");
    }

    [Fact]
    public async Task StackHttpProbeTool_ForwardsOptionalHeadersAndMethod()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.HttpProbeAsync("http://localhost:8080/health", "HEAD", "app.local", "https://example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "localhost",
                Method = "HEAD",
                Url = "http://localhost:8080/health",
                HostHeader = "app.local",
                OriginHeader = "https://example.com",
                StatusCode = 200,
                Interpretation = "Application responded successfully.",
            });

        var tool = new StackHttpProbeTool();

        var response = await tool.ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "http://localhost:8080/health",
            "HEAD",
            "app.local",
            "https://example.com",
            CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Method.Should().Be("HEAD");
        response.Data.HostHeader.Should().Be("app.local");
        response.Data.OriginHeader.Should().Be("https://example.com");
    }

    [Fact]
    public async Task StackHttpProbeTool_UsesStatusEvidenceForHttpResponses()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.HttpProbeAsync("http://localhost:8080/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "localhost",
                Method = "GET",
                Url = "http://localhost:8080/",
                StatusCode = 302,
                Error = "HTTP 302 Found",
                Interpretation = "Application returned a redirect; verify base URL and reverse-proxy configuration.",
            });

        var tool = new StackHttpProbeTool();

        var response = await tool.ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "http://localhost:8080/",
            "GET",
            null,
            null,
            CancellationToken.None);

        response.Evidence.Should().ContainSingle().Which.Should().Be("Probe status: HTTP 302 Found");
    }

    [Fact]
    public async Task StackFixSuggestionsTool_IncludesConnectivityDrivenSuggestion()
    {
        var docker = new Mock<IDockerAccessLayer>();
        var adapters = Array.Empty<IDomainAdapter>();

        docker.Setup(access => access.GetServicesAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "api",
                    ContainerId = "svc-api",
                    Image = "demo-api",
                    Status = "running",
                    Health = HealthStatus.Healthy,
                    DependsOn = ["db"],
                },
                new ServiceInfo
                {
                    Name = "db",
                    ContainerId = "svc-db",
                    Image = "postgres:16",
                    Status = "running",
                    Health = HealthStatus.Healthy,
                    Ports = ["5432/tcp"],
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary());
        docker.Setup(access => access.GetContainerLogsAsync(It.IsAny<string>(), 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        docker.Setup(access => access.CheckConnectivityAsync("svc-api", "db", 5432, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConnectivityResult
            {
                SourceService = "api",
                TargetService = "db",
                TargetPort = 5432,
                Status = ConnectivityStatus.TcpRefused,
            });

        var tool = new StackFixSuggestionsTool();

        var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, adapters, "demo", CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data.Should().Contain(suggestion => suggestion.Category == "dependency_connectivity");
        response.Data!.Should().Contain(suggestion => suggestion.Confidence == "high");
    }

    [Fact]
    public async Task StackDiffTool_DetectsComposeAndRuntimeDrift()
    {
        var composeFile = Path.Combine(Path.GetTempPath(), $"docker-doctor-diff-{Guid.NewGuid():N}.yml");
        await File.WriteAllTextAsync(
            composeFile,
            """
            services:
              api:
                image: demo-api:1.0
                ports:
                  - "8080:80"
                networks:
                  - demo_default
                depends_on:
                  - db
                healthcheck:
                  test: ["CMD", "curl", "-f", "http://localhost/health"]
              db:
                image: postgres:16
                ports:
                  - "5432:5432"
            """);

        try
        {
            var docker = new Mock<IDockerAccessLayer>();
            docker.Setup(access => access.DiscoverStacksAsync("demo", It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                [
                    new StackInfo
                    {
                        ProjectName = "demo",
                        ComposeFiles = [composeFile],
                    },
                ]);
            docker.Setup(access => access.GetServicesAsync("demo", It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                [
                    new ServiceInfo
                    {
                        Name = "api",
                        Image = "demo-api:2.0",
                        Ports = ["0.0.0.0:9090->80/tcp"],
                        Networks = ["other_default"],
                        DependsOn = [],
                        Health = HealthStatus.NoHealthcheck,
                    },
                    new ServiceInfo
                    {
                        Name = "worker",
                        Image = "demo-worker:latest",
                        Ports = ["8081/tcp"],
                        Networks = ["demo_default"],
                        Health = HealthStatus.Healthy,
                    },
                ]);

            var tool = new StackDiffTool();
            var parser = new ComposeFileParser();

            var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, parser, "demo", CancellationToken.None);

            response.Data.Should().NotBeNull();
            response.Data!.DriftDetected.Should().BeTrue();
            response.Data.Findings.Should().Contain(finding => finding.Rule == "missing_in_runtime" && finding.Service == "db");
            response.Data.Findings.Should().Contain(finding => finding.Rule == "unexpected_runtime_service" && finding.Service == "worker");
            response.Data.Findings.Should().Contain(finding => finding.Rule == "image_drift" && finding.Service == "api");
            response.Data.Findings.Should().Contain(finding => finding.Rule == "published_port_drift" && finding.Service == "api");
            response.Data.Findings.Should().Contain(finding => finding.Rule == "network_drift" && finding.Service == "api");
            response.Data.Findings.Should().Contain(finding => finding.Rule == "healthcheck_missing_runtime" && finding.Service == "api");
        }
        finally
        {
            File.Delete(composeFile);
        }
    }

    [Fact]
    public async Task StackDiffTool_IgnoresImplicitDefaultNetworks_AndUnpublishedExposedPorts()
    {
        var composeFile = Path.Combine(Path.GetTempPath(), $"docker-doctor-joplin-{Guid.NewGuid():N}.yml");
        await File.WriteAllTextAsync(
            composeFile,
            """
            services:
              app:
                image: joplin/server:latest
                ports:
                  - "22300:22300"
                depends_on:
                  - db
              db:
                image: postgres:15
            """);

        try
        {
            var docker = new Mock<IDockerAccessLayer>();
            docker.Setup(access => access.DiscoverStacksAsync("joplin", It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                [
                    new StackInfo
                    {
                        ProjectName = "joplin",
                        ComposeFiles = [composeFile],
                    },
                ]);
            docker.Setup(access => access.GetServicesAsync("joplin", It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                [
                    new ServiceInfo
                    {
                        Name = "app",
                        Image = "joplin/server:latest",
                        Ports = ["0.0.0.0:22300->22300/tcp"],
                        Networks = ["joplin_default"],
                        DependsOn = ["db"],
                    },
                    new ServiceInfo
                    {
                        Name = "db",
                        Image = "postgres:15",
                        Ports = ["5432/tcp"],
                        Networks = ["joplin_default"],
                    },
                ]);

            var response = await new StackDiffTool().ExecuteAsync(
                TestResponseFactory.Create(),
                docker.Object,
                new ComposeFileParser(),
                "joplin",
                CancellationToken.None);

            response.Data.Should().NotBeNull();
            response.Data!.DriftDetected.Should().BeFalse();
            response.Data.Findings.Should().NotContain(finding => finding.Rule == "network_drift");
            response.Data.Findings.Should().NotContain(finding => finding.Rule == "target_port_drift" && finding.Service == "db");
            response.Data.NormalizationNotes.Should().NotBeEmpty();
        }
        finally
        {
            File.Delete(composeFile);
        }
    }

    [Fact]
    public async Task StackDiffTool_NormalizesHostNetworkMode_AndExternalNetworkNames()
    {
        var adguardCompose = Path.Combine(Path.GetTempPath(), $"docker-doctor-adguard-{Guid.NewGuid():N}.yml");
        var sqlCompose = Path.Combine(Path.GetTempPath(), $"docker-doctor-sql-{Guid.NewGuid():N}.yml");
        await File.WriteAllTextAsync(
            adguardCompose,
            """
            services:
              adguardhome:
                image: adguard/adguardhome
                network_mode: host
            """);
        await File.WriteAllTextAsync(
            sqlCompose,
            """
            services:
              sql-server-db:
                image: mcr.microsoft.com/mssql/server
                ports:
                  - "1433:1433"
                networks:
                  - dbnet
            networks:
              dbnet:
                external: true
                name: database_shared_network
            """);

        try
        {
            var docker = new Mock<IDockerAccessLayer>();
            docker.Setup(access => access.DiscoverStacksAsync("adguard", It.IsAny<CancellationToken>()))
                .ReturnsAsync([new StackInfo { ProjectName = "adguard", ComposeFiles = [adguardCompose] }]);
            docker.Setup(access => access.GetServicesAsync("adguard", It.IsAny<CancellationToken>()))
                .ReturnsAsync([new ServiceInfo { Name = "adguardhome", Image = "adguard/adguardhome", Networks = ["host"] }]);

            var adguardResponse = await new StackDiffTool().ExecuteAsync(
                TestResponseFactory.Create(),
                docker.Object,
                new ComposeFileParser(),
                "adguard",
                CancellationToken.None);

            adguardResponse.Data!.DriftDetected.Should().BeFalse();

            docker.Reset();
            docker.Setup(access => access.DiscoverStacksAsync("docker-services", It.IsAny<CancellationToken>()))
                .ReturnsAsync([new StackInfo { ProjectName = "docker-services", ComposeFiles = [sqlCompose] }]);
            docker.Setup(access => access.GetServicesAsync("docker-services", It.IsAny<CancellationToken>()))
                .ReturnsAsync(
                [
                    new ServiceInfo
                    {
                        Name = "sql-server-db",
                        Image = "mcr.microsoft.com/mssql/server",
                        Ports = ["0.0.0.0:1433->1433/tcp"],
                        Networks = ["database_shared_network"],
                    },
                ]);

            var sqlResponse = await new StackDiffTool().ExecuteAsync(
                TestResponseFactory.Create(),
                docker.Object,
                new ComposeFileParser(),
                "docker-services",
                CancellationToken.None);

            sqlResponse.Data!.DriftDetected.Should().BeFalse();
            sqlResponse.Data.NormalizationNotes.Should().Contain(note => note.Contains("External network 'dbnet'"));
        }
        finally
        {
            File.Delete(adguardCompose);
            File.Delete(sqlCompose);
        }
    }

    [Fact]
    public async Task StackTimelineTool_ReturnsOrderedLifecycleAndErrorEvents()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "api",
                    ContainerId = "svc-api",
                    Image = "demo-api:latest",
                    LastStarted = new DateTimeOffset(2026, 03, 25, 10, 00, 00, TimeSpan.Zero),
                    RestartCount = 2,
                },
            ]);
        docker.Setup(access => access.GetContainerLogsAsync("svc-api", 80, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                "2026-03-25T10:00:05Z INFO server started on port 80",
                "2026-03-25T10:00:07Z WARN retrying dependency connection",
                "2026-03-25T10:00:10Z ERROR failed to connect to db",
            ]);

        var tool = new StackTimelineTool();

        var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, "demo", 80, 10, CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.EventCount.Should().BeGreaterThanOrEqualTo(3);
        response.Data.Events.Should().Contain(entry => entry.EventType == "service_restarted" && entry.Service == "api");
        response.Data.Events.Should().Contain(entry => entry.EventType == "warning" && entry.Detail!.Contains("retrying", StringComparison.OrdinalIgnoreCase));
        response.Data.Events.Should().Contain(entry => entry.EventType == "error" && entry.Detail!.Contains("failed to connect", StringComparison.OrdinalIgnoreCase));
        response.Data.Events.Should().BeInDescendingOrder(entry => entry.Timestamp);
    }

    [Fact]
    public async Task StackSmokeTestTool_ReturnsPassForHealthyReachableStack()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "api",
                    ContainerId = "svc-api",
                    Image = "demo-api:latest",
                    DependsOn = ["db"],
                    Ports = ["0.0.0.0:8080->80/tcp"],
                    Health = HealthStatus.Healthy,
                },
                new ServiceInfo
                {
                    Name = "db",
                    ContainerId = "svc-db",
                    Image = "postgres:16",
                    Ports = ["5432/tcp"],
                    Health = HealthStatus.Healthy,
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("demo", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary
            {
                OverallStatus = HealthStatus.Healthy,
            });
        docker.Setup(access => access.CheckConnectivityAsync("svc-api", "db", 5432, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConnectivityResult
            {
                SourceService = "api",
                TargetService = "db",
                TargetPort = 5432,
                Status = ConnectivityStatus.Reachable,
            });
        docker.Setup(access => access.HttpProbeAsync("http://localhost:8080/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "api",
                Method = "GET",
                Url = "http://localhost:8080/",
                StatusCode = 200,
                Interpretation = "Application responded successfully.",
            });

        var tool = new StackSmokeTestTool();

        var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, "demo", CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Status.Should().Be("pass");
        response.Data.Checks.Should().Contain(check => check.Name == "stack_health" && check.Status == "pass");
        response.Data.Checks.Should().Contain(check => check.Name == "dependency_connectivity" && check.Status == "pass");
        response.Data.Checks.Should().Contain(check => check.Name == "http_probe" && check.Status == "pass");
    }

    [Fact]
    public async Task StackSmokeTestTool_ProbesCustomPublishedPortForHttpApp()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "app",
                    ContainerId = "svc-app",
                    Image = "joplin/server:latest",
                    Ports = ["0.0.0.0:22300->22300/tcp"],
                    Health = HealthStatus.Healthy,
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary
            {
                OverallStatus = HealthStatus.Healthy,
            });
        docker.Setup(access => access.GetContainerLogsAsync("svc-app", 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        docker.Setup(access => access.HttpProbeAsync("http://localhost:22300/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "app",
                Method = "GET",
                Url = "http://localhost:22300/",
                StatusCode = 200,
                Interpretation = "Application responded successfully.",
            });

        var response = await new StackSmokeTestTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "joplin",
            CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Checks.Should().Contain(check => check.Name == "http_probe" && check.Target == "app:22300" && check.Status == "pass");
    }

    [Fact]
    public async Task StackSmokeTestTool_DoesNotFailValidationForLoopbackOriginProbeArtifacts()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "app",
                    ContainerId = "svc-app",
                    Image = "joplin/server:latest",
                    Ports = ["0.0.0.0:22300->22300/tcp"],
                    Health = HealthStatus.Healthy,
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary
            {
                OverallStatus = HealthStatus.Healthy,
            });
        docker.Setup(access => access.GetContainerLogsAsync("svc-app", 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                "03:00:16 1|app | 2026-03-25 03:00:16: [error] App: 404: GET /: ::ffff:172.18.0.1: Invalid origin: http://localhost:22300",
                "03:00:17 1|app | 2026-03-25 03:00:17: [error] App: 404: GET /: ::ffff:172.18.0.1: Invalid origin: http://localhost:22300",
            ]);
        docker.Setup(access => access.HttpProbeAsync("http://localhost:22300/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "app",
                Method = "GET",
                Url = "http://localhost:22300/",
                StatusCode = 404,
                Error = "HTTP 404 Not Found",
                BodyPreview = "Invalid origin: http://localhost:22300",
                Interpretation = "Application may be rejecting the supplied Origin header or configured base URL.",
            });

        var response = await new StackSmokeTestTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "joplin",
            CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Status.Should().Be("degraded");
        response.Data.Checks.Should().Contain(check => check.Name == "validation" && check.Status == "pass");
        response.Data.Checks.Should().Contain(check => check.Name == "http_probe" && check.Status == "degraded");
    }

    [Fact]
    public async Task StackSmokeTestTool_FailsWhenValidationFindingsContainRepeatedErrors()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("adguard", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "adguardhome",
                    ContainerId = "svc-adguard",
                    Image = "adguard/adguardhome",
                    Health = HealthStatus.Healthy,
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("adguard", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary
            {
                OverallStatus = HealthStatus.Healthy,
                Issues = [new HealthIssue { Service = "adguardhome", Severity = Severity.Info, Message = "No healthcheck configured" }],
                TopHealthBlockers = ["No healthcheck configured"],
            });
        docker.Setup(access => access.GetContainerLogsAsync("svc-adguard", 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                "2026/03/25 05:47:40.804999 [error] dnsproxy: exchanging with 217.218.155.155:53 over udp: i/o timeout",
                "2026/03/25 05:47:41.804999 [error] dnsproxy: exchanging with 217.218.155.155:53 over udp: i/o timeout",
                "2026/03/25 05:47:42.804999 [error] dnsproxy: exchanging with 217.218.155.155:53 over udp: i/o timeout",
            ]);

        var response = await new StackSmokeTestTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "adguard",
            CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Status.Should().Be("fail");
        response.Data.Checks.Should().Contain(check => check.Name == "validation" && check.Status == "fail");
    }

    [Fact]
    public async Task StackFixSuggestionsTool_AddsMissingHealthcheckSuggestion()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("docker-services", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "sql-server-db",
                    ContainerId = "svc-sql",
                    Image = "mcr.microsoft.com/mssql/server",
                    Health = HealthStatus.NoHealthcheck,
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("docker-services", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary
            {
                Issues = [new HealthIssue { Service = "sql-server-db", Severity = Severity.Info, Message = "No healthcheck configured" }],
            });
        docker.Setup(access => access.GetContainerLogsAsync("svc-sql", 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var response = await new StackFixSuggestionsTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            Array.Empty<IDomainAdapter>(),
            "docker-services",
            CancellationToken.None);

        response.Data.Should().Contain(suggestion => suggestion.Category == "missing_healthcheck");
    }

    [Fact]
    public async Task StackFixSuggestionsTool_AddsOriginBaseUrlSuggestion()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "app",
                    ContainerId = "svc-app",
                    Image = "joplin/server:latest",
                    Health = HealthStatus.Healthy,
                    Ports = ["0.0.0.0:22300->22300/tcp"],
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary());
        docker.Setup(access => access.GetContainerLogsAsync("svc-app", 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        docker.Setup(access => access.HttpProbeAsync("http://localhost:22300/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "localhost",
                Method = "GET",
                Url = "http://localhost:22300/",
                StatusCode = 404,
                Error = "HTTP 404 Not Found",
                BodyPreview = "Invalid origin: http://localhost:22300",
                Interpretation = "Application may be rejecting the supplied Origin header or configured base URL.",
            });

        var response = await new StackFixSuggestionsTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            Array.Empty<IDomainAdapter>(),
            "joplin",
            CancellationToken.None);

        response.Data.Should().Contain(suggestion => suggestion.Category == "origin_base_url");
    }

    [Fact]
    public async Task StackFixSuggestionsTool_DoesNotEscalateLoopbackOriginProbeArtifactsAsLogErrors()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "app",
                    ContainerId = "svc-app",
                    Image = "joplin/server:latest",
                    Health = HealthStatus.Healthy,
                    Ports = ["0.0.0.0:22300->22300/tcp"],
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("joplin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary());
        docker.Setup(access => access.GetContainerLogsAsync("svc-app", 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                "03:00:16 1|app | 2026-03-25 03:00:16: [error] App: 404: GET /: ::ffff:172.18.0.1: Invalid origin: http://localhost:22300",
                "03:00:17 1|app | 2026-03-25 03:00:17: [error] App: 404: GET /: ::ffff:172.18.0.1: Invalid origin: http://localhost:22300",
            ]);
        docker.Setup(access => access.HttpProbeAsync("http://localhost:22300/", "GET", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HttpProbeResult
            {
                Service = "app",
                Method = "GET",
                Url = "http://localhost:22300/",
                StatusCode = 404,
                Error = "HTTP 404 Not Found",
                BodyPreview = "Invalid origin: http://localhost:22300",
                Interpretation = "Application may be rejecting the supplied Origin header or configured base URL.",
            });

        var response = await new StackFixSuggestionsTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            Array.Empty<IDomainAdapter>(),
            "joplin",
            CancellationToken.None);

        response.Data.Should().Contain(suggestion => suggestion.Category == "origin_base_url");
        response.Data.Should().NotContain(suggestion =>
            suggestion.Category == "log_pattern"
            || suggestion.Category == "recent_errors");
    }

    [Fact]
    public async Task StackFixSuggestionsTool_AddsRecurringTimeoutSuggestion()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.GetServicesAsync("adguard", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ServiceInfo
                {
                    Name = "adguardhome",
                    ContainerId = "svc-adguard",
                    Image = "adguard/adguardhome",
                    Health = HealthStatus.Healthy,
                },
            ]);
        docker.Setup(access => access.GetHealthSummaryAsync("adguard", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HealthSummary());
        docker.Setup(access => access.GetContainerLogsAsync("svc-adguard", 120, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                "2026/03/25 05:47:40.804999 [error] dnsproxy: exchanging with 217.218.155.155:53 over udp: i/o timeout",
                "2026/03/25 05:47:41.804999 [error] dnsproxy: exchanging with 217.218.155.155:53 over udp: i/o timeout",
                "2026/03/25 05:47:42.804999 [error] dnsproxy: exchanging with 217.218.155.155:53 over udp: i/o timeout",
            ]);

        var response = await new StackFixSuggestionsTool().ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            Array.Empty<IDomainAdapter>(),
            "adguard",
            CancellationToken.None);

        response.Data.Should().Contain(suggestion => suggestion.Category == "recurring_timeout");
    }

    [Fact]
    public async Task StackConnectivityMatrixTool_ReturnsDerivedConnectivityChecks()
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
                    Status = "running",
                    Health = HealthStatus.Healthy,
                    DependsOn = ["db"],
                },
                new ServiceInfo
                {
                    Name = "db",
                    Image = "postgres:16",
                    Status = "running",
                    Health = HealthStatus.Healthy,
                    Ports = ["5432/tcp"],
                },
            ]);
        docker.Setup(access => access.CheckConnectivityAsync("svc-api", "db", 5432, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConnectivityResult
            {
                SourceService = "api",
                TargetService = "db",
                TargetPort = 5432,
                Status = ConnectivityStatus.Reachable,
                Resolves = true,
                TcpReachable = true,
                LikelyLayer = "network",
            });

        var tool = new StackConnectivityMatrixTool();

        var response = await tool.ExecuteAsync(TestResponseFactory.Create(), docker.Object, "demo", CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Results.Should().ContainSingle();
        response.Data.Results[0].TargetService.Should().Be("db");
        response.Data.Results[0].TargetPort.Should().Be(5432);
        response.Data.UnreachablePairs.Should().Be(0);
    }

    [Fact]
    public async Task StackConfigSummaryTool_ReturnsRestartPolicyAndHealthcheckData()
    {
        var composeFile = Path.Combine(Path.GetTempPath(), $"docker-doctor-config-{Guid.NewGuid():N}.yml");
        File.WriteAllText(
            composeFile,
            """
            services:
              web:
                image: nginx:latest
                restart: always
                ports:
                  - "8080:80"
                healthcheck:
                  test: ["CMD", "curl", "-f", "http://localhost"]
            """);

        try
        {
            var tool = new StackConfigSummaryTool();

            var response = await tool.ExecuteAsync(
                TestResponseFactory.Create(),
                new ComposeFileParser(),
                composeFile,
                CancellationToken.None);

            response.Data.Should().NotBeNull();
            response.Data!.Services.Should().ContainSingle();
            response.Data.Services[0].RestartPolicy.Should().Be("always");
            response.Data.Services[0].HasHealthcheck.Should().BeTrue();
        }
        finally
        {
            File.Delete(composeFile);
        }
    }

    [Fact]
    public async Task StackConfigSummaryTool_UsesNetworkModeWhenExplicitNetworksAreAbsent()
    {
        var composeFile = Path.Combine(Path.GetTempPath(), $"docker-doctor-config-network-mode-{Guid.NewGuid():N}.yml");
        File.WriteAllText(
            composeFile,
            """
            services:
              adguardhome:
                image: adguard/adguardhome
                network_mode: host
            """);

        try
        {
            var response = await new StackConfigSummaryTool().ExecuteAsync(
                TestResponseFactory.Create(),
                new ComposeFileParser(),
                composeFile,
                CancellationToken.None);

            response.Data.Should().NotBeNull();
            response.Data!.Services.Should().ContainSingle();
            response.Data.Services[0].Networks.Should().Equal("host");
        }
        finally
        {
            File.Delete(composeFile);
        }
    }

    [Fact]
    public async Task StackRecreateComponentTool_ForwardsDryRunRequest()
    {
        var docker = new Mock<IDockerAccessLayer>();
        docker.Setup(access => access.RecreateServiceAsync("demo", "api", true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecreateResult
            {
                Service = "api",
                DryRun = true,
                ActionsTaken = ["Would stop container", "Would recreate service"],
                PreviousStatus = "running",
                ValidationSummary = "Dry-run completed.",
            });

        var tool = new StackRecreateComponentTool();

        var response = await tool.ExecuteAsync(
            TestResponseFactory.Create(),
            docker.Object,
            "demo",
            "api",
            true,
            CancellationToken.None);

        response.Data.Should().NotBeNull();
        response.Data!.Service.Should().Be("api");
        response.Data.DryRun.Should().BeTrue();
        response.Data.ActionsTaken.Should().Contain("Would recreate service");
    }
}
