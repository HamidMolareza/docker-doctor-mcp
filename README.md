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
| 11 | `stack_diff` | Compare compose-file intent with runtime state to detect service, image, port, network, dependency, and healthcheck drift | 🟢 Read-only |
| 12 | `stack_timeline` | Build a lightweight recent event timeline from container metadata and logs, including starts, restarts, warnings, and errors | 🟢 Read-only |
| 13 | `stack_smoke_test` | Run a compact post-change smoke test across stack health, dependency reachability, and HTTP checks | 🟢 Read-only |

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
- `stack_http_probe` now returns `request_headers` so header-sensitive behavior can be debugged without guessing what was sent.
- `stack_diff` highlights config-vs-runtime drift using discovered compose files and current containers.
- `stack_diff` returns `normalization_notes` that explain how implicit default networks, `network_mode`, external network names, and explicit published ports were normalized before comparison.
- `stack_timeline` summarizes recent lifecycle, warning, and error events without dumping full logs.
- `stack_smoke_test` provides a fast post-change verdict before or after `stack_recreate_component`.
- `stack_smoke_test` now degrades or fails when derived validation findings or repeated recent error patterns indicate the stack is not safely healthy, even if containers are still running.
- `stack_recreate_component` should be called with `dryRun=true` before real execution.
- Secret redaction is applied to all tool responses before they are returned.
- Audit and error logs are optional and can be configured with `DOCKER_DOCTOR_AUDIT_LOG_PATH` and `DOCKER_DOCTOR_ERROR_LOG_PATH`.
- Debug mode is optional and can be enabled with `DOCKER_DOCTOR_DEBUG=true`.
- File-based logging is implemented with Serilog sinks.
- Audit logs are written as JSON Lines and include tool name, success/failure, and token metadata.
- In debug mode, audit logs include the full redacted response payload, evidence, suggestions, and metadata.
- Error logs are written as JSON Lines and capture only error/critical failures, including unhandled exceptions and startup failures.
- Error entries include a concise summary plus exception type, message, optional detail, and stack trace when available.
- Startup lifecycle phases such as `builder_created`, `services_registered`, `mcp_registered`, `host_built`, and `run_starting` are written to the audit log, while `startup_failure` is written to both audit and error logs to help diagnose MCP handshake failures like `connection closed: initialize response`.

## Suggested Workflows

### Drift diagnosis

```text
stack_discover(project)         → find compose files and runtime services
stack_diff(project)             → detect runtime drift from compose intent
stack_validate(project)         → confirm whether drift caused active failures
```

### Recent incident triage

```text
stack_health_summary(project)   → identify unhealthy services
stack_timeline(project)         → see recent lifecycle and error events
stack_recent_errors(project)    → inspect clustered repeated failures
```

### Post-change verification

```text
stack_smoke_test(project)       → fast pass/degraded/fail verdict
stack_health_summary(project)   → inspect detailed service state
stack_http_probe(url)           → verify user-facing endpoint behavior
```

Smoke verdict rules are deterministic:
- `fail` when blocking validation signals exist, such as repeated error patterns, failing dependencies, or unhealthy services
- `degraded` when only advisory findings exist, such as missing healthchecks or healthy containers with unresolved warnings
- `pass` only when health, derived validation, connectivity, and lightweight HTTP checks are all clean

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
