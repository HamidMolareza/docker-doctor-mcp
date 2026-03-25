# AGENTS.md — Docker Doctor MCP

## Project Overview
This is a `.NET 10` MCP server for Docker diagnostics. It uses stdio transport and returns structured, redacted `DockerDoctorResponse<T>` envelopes to AI agents.

## Build & Test
```bash
dotnet build docker-doctor-mcp.sln
dotnet test tests/DockerDoctor.Tests/DockerDoctor.Tests.csproj
```

## Code Conventions
- Target framework: `net10.0`
- Nullable reference types: enabled everywhere
- Prefer `init` properties on models and response DTOs
- JSON property names use `snake_case` via `[JsonPropertyName]`
- Keep one MCP tool class per file in `src/DockerDoctor.Mcp/Tools/`
- Tool classes use `[McpServerToolType]` and `[McpServerTool]`
- All tool methods return `DockerDoctorResponse<T>`
- Mutating tools must expose a `dryRun` parameter with a safe default

## Architecture Layers
1. **DockerDoctor.Core** — Models, enums, and abstractions such as `IDockerAccessLayer`, `IDomainAdapter`, and `ISecretRedactor`
2. **DockerDoctor.Infrastructure** — Docker access, compose parsing, domain adapters, and secret redaction
3. **DockerDoctor.Mcp** — MCP entry point, tool implementations, and response/middleware pipeline

## Response Pipeline
- `DockerDoctorResponseFactory` creates consistent response envelopes and token metadata
- secret redaction runs as post-processing before responses are returned
- all final responses should carry `secrets_redacted: true`
- optional audit and error logs can be enabled with `DOCKER_DOCTOR_AUDIT_LOG_PATH` and `DOCKER_DOCTOR_ERROR_LOG_PATH`
- optional debug mode can be enabled with `DOCKER_DOCTOR_DEBUG=true` to increase runtime and audit log verbosity
- bootstrap startup phases are written to the audit log and bootstrap failures are also written to the error log to help diagnose MCP initialization and handshake failures
- file log sinks are implemented with Serilog; avoid adding console sinks that could interfere with stdio MCP traffic

## Tool Surface
- Read-only tools: `docker_host_summary`, `stack_discover`, `stack_health_summary`, `stack_recent_errors`, `stack_connectivity_matrix`, `stack_http_probe`, `stack_config_summary`, `stack_validate`, `stack_fix_suggestions`, `stack_diff`, `stack_timeline`, `stack_smoke_test`
- Mutating tool: `stack_recreate_component`
- `stack_http_probe` supports optional `method`, `hostHeader`, and `originHeader`
- `stack_http_probe` returns a safe `request_headers` summary so Host/Origin-sensitive behavior can be debugged from the tool response
- `stack_diff` compares discovered compose metadata with current runtime state to detect drift
- `stack_diff` reports `normalization_notes` describing how implicit defaults and external network names were normalized
- `stack_timeline` summarizes recent starts, restarts, warnings, and errors without returning raw logs
- `stack_smoke_test` is the preferred fast verification tool after config or recreate changes and now degrades/fails when derived validation or repeated error signals are present
- `stack_recreate_component` should be exercised with `dryRun=true` before real execution

## Safety
- Read-only tools require no extra confirmation
- Mutating operations must remain scoped to single-service recreation
- redact secrets before returning any evidence, suggestions, or embedded data
