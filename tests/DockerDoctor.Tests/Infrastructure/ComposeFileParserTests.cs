using DockerDoctor.Infrastructure.Docker;
using FluentAssertions;

namespace DockerDoctor.Tests.Infrastructure;

public sealed class ComposeFileParserTests
{
    [Fact]
    public void Parse_ReadsServicesWithMappingsAndSequences()
    {
        var parser = new ComposeFileParser();
        var composeFile = Path.Combine(Path.GetTempPath(), $"docker-doctor-{Guid.NewGuid():N}.yml");

        File.WriteAllText(
            composeFile,
            """
            services:
              api:
                image: sample-api:latest
                restart: unless-stopped
                ports:
                  - "8080:80"
                environment:
                  ASPNETCORE_ENVIRONMENT: Development
                  CONNECTION_STRING: Server=db;Password=super-secret
                volumes:
                  - "./data:/app/data"
                networks:
                  - default
                depends_on:
                  - db
                healthcheck:
                  test: ["CMD", "curl", "-f", "http://localhost/health"]
                  interval: 30s
                  timeout: 5s
                  retries: 3
              db:
                build:
                  context: ./db
                environment:
                  - POSTGRES_PASSWORD=postgres
            """);

        try
        {
            var services = parser.Parse(composeFile);

            services.Should().ContainKeys("api", "db");
            services["api"].Image.Should().Be("sample-api:latest");
            services["api"].Restart.Should().Be("unless-stopped");
            services["api"].Ports.Should().Contain("8080:80");
            services["api"].Environment.Should().ContainKey("ASPNETCORE_ENVIRONMENT");
            services["api"].DependsOn.Should().ContainSingle().Which.Should().Be("db");
            services["api"].Healthcheck.Should().NotBeNull();
            services["api"].Healthcheck!.Test.Should().Contain("curl");
            services["db"].Build.Should().Be("./db");
            services["db"].Environment.Should().ContainKey("POSTGRES_PASSWORD");
        }
        finally
        {
            File.Delete(composeFile);
        }
    }

    [Fact]
    public void Parse_FormatsLongSyntaxVolumesAsReadableMounts()
    {
        var parser = new ComposeFileParser();
        var composeFile = Path.Combine(Path.GetTempPath(), $"docker-doctor-volumes-{Guid.NewGuid():N}.yml");

        File.WriteAllText(
            composeFile,
            """
            services:
              adguard:
                image: adguard/adguardhome
                volumes:
                  - type: bind
                    source: ./workdir
                    target: /opt/adguardhome/work
                  - type: bind
                    source: ./confdir
                    target: /opt/adguardhome/conf
                    read_only: true
            """);

        try
        {
            var services = parser.Parse(composeFile);

            services.Should().ContainKey("adguard");
            services["adguard"].Volumes.Should().Equal(
                "./workdir:/opt/adguardhome/work",
                "./confdir:/opt/adguardhome/conf:ro");
        }
        finally
        {
            File.Delete(composeFile);
        }
    }
}
