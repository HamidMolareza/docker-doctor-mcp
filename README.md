# Docker Doctor MCP

`docker-doctor-mcp` is a Model Context Protocol server for Docker and Docker Compose diagnostics, validation, connectivity analysis, and safe remediation.

It gives agents and operators structured, token-efficient answers instead of raw `docker` command output.

## Runtime

- `.NET 10` / `net10.0`
- stdio MCP transport
- layered projects: `DockerDoctor.Core`, `DockerDoctor.Infrastructure`, `DockerDoctor.Mcp`

## Implemented Tools

| # | Tool | Description | Safety |
|---|------|-------------|--------|
| 1 | `docker_host_summary` | Docker daemon availability, engine/compose versions, host counts, networks, volumes, disk summary | 🟢 Read-only |
| 2 | `stack_discover` | Discover Compose stacks, services, compose files, networks, volumes, bind mounts, and dependencies | 🟢 Read-only |
| 3 | `stack_health_summary` | Stack and per-service health, running state, restart counts, exit codes, ports, and classifications | 🟢 Read-only |
| 4 | `stack_recent_errors` | Cluster recent log failures into compact patterns with counts and samples | 🟢 Read-only |
| 5 | `stack_connectivity_matrix` | DNS/TCP connectivity checks between relevant service pairs | 🟢 Read-only |
| 6 | `stack_http_probe` | HTTP probe with optional method, `Host`, and `Origin` headers plus interpretation hints | 🟢 Read-only |
| 7 | `stack_config_summary` | Compose-file summary with ports, env keys, volumes, networks, restart policy, and healthchecks | 🟢 Read-only |
| 8 | `stack_validate` | Validation findings for health, logs, ports, dependencies, connectivity, and HTTP reachability | 🟢 Read-only |
| 9 | `stack_fix_suggestions` | Prioritized remediation suggestions with evidence, safety level, and confidence | 🟢 Read-only |
| 10 | `stack_recreate_component` | Safe single-service recreate with explicit `dryRun` preview support | 🟡 Mutating |

## Response Contract

Every tool returns a `DockerDoctorResponse<T>` envelope with:

- `schema_version`
- `tool`
- `success`
- `error`
- `data`
- `evidence`
- `suggestions`
- `secrets_redacted`
- `metadata.estimated_tokens`
- `metadata.raw_equivalent_tokens`
- `metadata.token_savings_percent`
- `metadata.duration_ms`

## Quick Start

### Build

```bash
dotnet build docker-doctor-mcp.sln
```

### Test

```bash
dotnet test tests/DockerDoctor.Tests/DockerDoctor.Tests.csproj
```

### Run from source

```bash
dotnet run --project src/DockerDoctor.Mcp/DockerDoctor.Mcp.csproj
```

### Run as a container

```bash
docker build -t docker-doctor-mcp .
docker run -i --rm \
  -v /var/run/docker.sock:/var/run/docker.sock \
  docker-doctor-mcp
```

### Codex CLI config

```toml
[mcp_servers.docker-doctor]
command = "docker"
args = [
  "run", "-i", "--rm",
  "-v", "/var/run/docker.sock:/var/run/docker.sock",
  "docker-doctor-mcp"
]
```

### Local DLL config with log paths

```toml
[mcp_servers.docker-doctor]
command = "dotnet"
args = [
  "/home/home/my-files/projects/docker-doctor-mcp/src/DockerDoctor.Mcp/bin/Debug/net10.0/docker-doctor-mcp.dll"
]
env = {
  DOCKER_DOCTOR_AUDIT_LOG_PATH = "/tmp/docker-doctor-audit.jsonl",
  DOCKER_DOCTOR_ERROR_LOG_PATH = "/tmp/docker-doctor-error.jsonl",
  DOCKER_DOCTOR_DEBUG = "true"
}
```

## Notes

- `stack_http_probe` accepts optional `method`, `hostHeader`, and `originHeader`.
- `stack_recreate_component` should be called with `dryRun=true` before real execution.
- Secret redaction is applied to all tool responses before they are returned.
- Audit and error logs are optional and can be configured with `DOCKER_DOCTOR_AUDIT_LOG_PATH` and `DOCKER_DOCTOR_ERROR_LOG_PATH`.
- Debug mode is optional and can be enabled with `DOCKER_DOCTOR_DEBUG=true`.
- File-based logging is implemented with Serilog sinks.
- Audit logs are written as JSON Lines and include tool name, success/failure, and token metadata.
- In debug mode, audit logs include the full redacted response payload, evidence, suggestions, and metadata.
- Error logs are written as JSON Lines and capture warning/error/critical events, including unhandled exceptions.
- In debug mode, the error log also captures debug-level diagnostic messages for startup and Docker access operations.
- Startup lifecycle phases such as `builder_created`, `services_registered`, `mcp_registered`, `host_built`, `run_starting`, and `startup_failure` are logged to help diagnose MCP handshake failures like `connection closed: initialize response`.

## Project Structure

```text
docker-doctor-mcp/
├── src/
│   ├── DockerDoctor.Core/
│   ├── DockerDoctor.Infrastructure/
│   └── DockerDoctor.Mcp/
├── tests/
│   └── DockerDoctor.Tests/
├── docs/
├── skills/
├── Dockerfile
└── docker-doctor-mcp.sln
```

## Tech Stack

- `.NET 10`
- `ModelContextProtocol`
- `Docker.DotNet`
- `YamlDotNet`
- `xUnit` + `Moq` + `FluentAssertions`

## License

MIT
