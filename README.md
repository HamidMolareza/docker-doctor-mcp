# Docker Doctor MCP

A Model Context Protocol (MCP) server for Docker and Docker Compose diagnostics, health analysis, connectivity verification, and operator-safe remediation support.

## What It Does

Docker Doctor MCP provides AI agents and human operators with **structured, token-efficient Docker diagnostics** — replacing dozens of raw `docker` CLI calls with compact, evidence-backed summaries.

## MCP Tools

| # | Tool | Description | Safety |
|---|------|-------------|--------|
| 1 | `docker_host_summary` | Docker host overview: version, OS, container counts | 🟢 Read-only |
| 2 | `stack_discover` | Discover Compose stacks and services | 🟢 Read-only |
| 3 | `stack_health_summary` | Aggregated health for all services in a stack | 🟢 Read-only |
| 4 | `stack_recent_errors` | Clustered error patterns from container logs | 🟢 Read-only |
| 5 | `stack_connectivity_matrix` | DNS/TCP connectivity between service pairs | 🟢 Read-only |
| 6 | `stack_http_probe` | HTTP probe with status, timing, and body preview | 🟢 Read-only |
| 7 | `stack_config_summary` | Compact docker-compose.yml summary | 🟢 Read-only |
| 8 | `stack_validate` | Validation rules for common misconfigurations | 🟢 Read-only |
| 9 | `stack_fix_suggestions` | Prioritized fix suggestions with evidence | 🟢 Read-only |
| 10 | `stack_recreate_component` | Safe service recreate with dry-run support | 🟡 Mutating |

## Quick Start

### As a dotnet tool
```bash
dotnet run --project src/DockerDoctor.Mcp
```

### As a Docker container
```bash
docker build -t docker-doctor-mcp .
docker run -i --rm -v /var/run/docker.sock:/var/run/docker.sock docker-doctor-mcp
```

### Codex CLI config (`~/.codex/config.toml`)
```toml
[mcp_servers.docker-doctor]
command = "docker"
args = [
    "run", "-i", "--rm",
    "-v", "/var/run/docker.sock:/var/run/docker.sock",
    "docker-doctor-mcp"
]
```

## Project Structure

```
docker-doctor-mcp/
├── src/
│   ├── DockerDoctor.Core/            # Domain models, abstractions, enums
│   ├── DockerDoctor.Infrastructure/  # Docker.DotNet SDK, adapters, security
│   └── DockerDoctor.Mcp/            # MCP server entry point and tools
├── tests/
│   └── DockerDoctor.Tests/           # Unit and integration tests
├── Dockerfile
└── docker-doctor-mcp.sln
```

## Tech Stack

- **.NET 9** / C# 13
- **ModelContextProtocol** SDK (stdio transport)
- **Docker.DotNet** SDK for Docker Engine API access
- **YamlDotNet** for compose file parsing
- **xUnit** + **Moq** + **FluentAssertions** for testing

## License

MIT
