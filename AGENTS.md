# AGENTS.md — Docker Doctor MCP

## Project Overview
This is a .NET 9 MCP server for Docker diagnostics. It uses stdio transport and provides structured JSON responses to AI agents.

## Build & Test
```bash
dotnet build docker-doctor-mcp.sln
dotnet test tests/DockerDoctor.Tests/DockerDoctor.Tests.csproj
```

## Code Conventions
- Target framework: `net9.0`
- Nullable reference types: enabled everywhere
- Use `init` properties on models (records or classes with `{ get; init; }`)
- JSON property names: `snake_case` via `[JsonPropertyName]`
- MCP tools: one class per tool in `src/DockerDoctor.Mcp/Tools/`
- Tool classes use `[McpServerToolType]` and `[McpServerTool]` attributes
- All tool methods return `DockerDoctorResponse<T>` for a consistent envelope
- Secrets must be redacted via `ISecretRedactor` before returning responses
- Mutating tools must support a `dryRun` parameter (default: `false`)

## Architecture Layers
1. **DockerDoctor.Core** — Models, abstractions (`IDockerAccessLayer`, `IDomainAdapter`, `ISecretRedactor`), enums
2. **DockerDoctor.Infrastructure** — Docker.DotNet integration, compose parser, domain adapters, secret redactor
3. **DockerDoctor.Mcp** — MCP server entry point, tool implementations, middleware

## Safety
- Read-only tools: no confirmation needed
- Mutating tools (`stack_recreate_component`): support `dryRun` parameter
- All responses have `secrets_redacted: true` after post-processing
