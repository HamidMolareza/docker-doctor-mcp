# Docker Doctor MCP — Final Application Requirements

## 1. Product Summary

**docker-doctor-mcp** is a public MCP (Model Context Protocol) server that provides structured, token-efficient Docker and Docker Compose diagnostics for AI agents and human operators.

Instead of forcing agents to run many shell commands (`docker ps`, `docker logs`, `docker inspect`, `docker network inspect`, `docker exec`, `curl`, etc.), Docker Doctor returns compact, evidence-backed summaries and actionable diagnostics in a small number of MCP tool calls.

## 2. Technology Stack

| Component | Choice | Rationale |
|-----------|--------|-----------|
| Runtime | .NET 10 / C# 13 | Strong typing, modern SDK support, Docker.DotNet ecosystem |
| MCP SDK | ModelContextProtocol (NuGet) | Official .NET MCP SDK with stdio transport |
| Docker API | Docker.DotNet SDK | Structured API access, no shell parsing |
| Compose parsing | YamlDotNet | Parse docker-compose.yml into structured data |
| Transport | stdio | Standard MCP transport for CLI/agent integration |
| Testing | xUnit + Moq + FluentAssertions | Industry-standard .NET test stack |
| Packaging | Docker image (primary), dotnet tool (secondary) | Portable, no runtime dependency |

## 3. Architecture

### 3.1 Layer Overview

```
┌─────────────────────────────────────────────┐
│  DockerDoctor.Mcp (MCP Server + Tools)      │
│  - Program.cs (entry point, stdio transport) │
│  - Tools/ (10 MCP tool implementations)     │
│  - Middleware/ (secret redaction pipeline)   │
├─────────────────────────────────────────────┤
│  DockerDoctor.Infrastructure                 │
│  - Docker/ (DockerAccessLayer, client, parser)│
│  - Adapters/ (Postgres, Nginx, Redis)        │
│  - Security/ (SecretRedactor)                │
│  - Extensions/ (DI registration)             │
├─────────────────────────────────────────────┤
│  DockerDoctor.Core                           │
│  - Models/ (response DTOs, domain models)    │
│  - Abstractions/ (IDockerAccessLayer, etc.)  │
│  - Enums/ (Severity, HealthStatus, etc.)     │
└─────────────────────────────────────────────┘
```

### 3.2 Key Patterns

- **Uniform response envelope**: Every tool returns `DockerDoctorResponse<T>` with schema_version, success, data, evidence, suggestions, and metadata
- **Secret redaction as middleware**: Post-processing pipeline strips passwords, tokens, and connection strings before MCP response
- **Plugin architecture**: `IDomainAdapter` interface with assembly scanning for domain-specific adapters (Postgres, Nginx, Redis, etc.)
- **Token budget tracking**: `ResponseMetadata` reports estimated tokens vs raw CLI equivalent
- **Dry-run support**: Mutating tools accept `dryRun` parameter to preview actions

## 4. MCP Tools (MVP)

### 4.1 Read-Only Tools

| # | Tool Name | Purpose | Parameters |
|---|-----------|---------|------------|
| 1 | `docker_host_summary` | Docker host overview (version, OS, container counts, networks, disk) | — |
| 2 | `stack_discover` | Discover Compose stacks and standalone containers | `project?` |
| 3 | `stack_health_summary` | Aggregated health status for all services in a stack | `project` |
| 4 | `stack_recent_errors` | Extract and cluster recent error patterns from logs | `project`, `tailLines?` |
| 5 | `stack_connectivity_matrix` | DNS/TCP connectivity matrix between service pairs | `project` |
| 6 | `stack_http_probe` | HTTP probe with status code, timing, headers, body preview, and interpretation hints | `url`, `method?`, `hostHeader?`, `originHeader?` |
| 7 | `stack_config_summary` | Compact docker-compose.yml summary | `composeFile` |
| 8 | `stack_validate` | Validation rules: missing healthchecks, port conflicts, network issues | `project` |
| 9 | `stack_fix_suggestions` | Prioritized fix suggestions with evidence and remediation steps | `project` |

### 4.2 Mutating Tools

| # | Tool Name | Purpose | Parameters |
|---|-----------|---------|------------|
| 10 | `stack_recreate_component` | Safe service recreate (stop → remove → recreate) | `project`, `service`, `dryRun?` |

### 4.3 Additional Implemented Tools

| Tool Name | Purpose | Parameters |
|-----------|---------|------------|
| `stack_diff` | Compare running state vs compose-file expectations and highlight drift in services, images, ports, networks, dependencies, and healthchecks | `project` |
| `stack_timeline` | Lightweight event timeline derived from container metadata and recent logs | `project`, `tailLines?`, `maxEvents?` |
| `stack_smoke_test` | Compact post-change verification across health, dependency connectivity, and HTTP reachability | `project` |

## 5. Response Contract

All tool responses follow this envelope:

```json
{
  "schema_version": "1.0",
  "tool": "tool_name",
  "success": true,
  "error": null,
  "data": { ... },
  "evidence": ["container X restarted 5 times in 10 minutes"],
  "suggestions": ["Consider adding a healthcheck to service Y"],
  "secrets_redacted": true,
  "metadata": {
    "estimated_tokens": 150,
    "raw_equivalent_tokens": 800,
    "token_savings_percent": 81.25,
    "duration_ms": 234
  }
}
```

## 6. Safety Requirements

- **Read-only by default**: 9 of 10 MVP tools are purely read-only
- **Dry-run for mutations**: `stack_recreate_component` defaults to `dryRun=false` but supports preview mode
- **Secret redaction**: All responses pass through regex-based redaction before return
- **No destructive operations**: No `docker rm -f`, `docker system prune`, or volume deletion in v1
- **Confirmation model**: Mutating tools document their safety level in the MCP tool description

## 7. Domain Adapters

Extensible adapter pattern for domain-specific diagnostics:

| Adapter | Detects By | Diagnostics |
|---------|------------|-------------|
| Postgres | Image contains "postgres" | pg_isready, connection pools, slow queries |
| Nginx | Image contains "nginx" | Config syntax, upstream failures |
| Redis | Image contains "redis" | Memory usage, connected clients, persistence |

Future adapters: MySQL, MongoDB, RabbitMQ, Elasticsearch, etc.

## 8. Packaging & Distribution

### 8.1 Docker Image (Primary)
```bash
docker build -t docker-doctor-mcp .
docker run -i --rm -v /var/run/docker.sock:/var/run/docker.sock docker-doctor-mcp
```

### 8.2 Dotnet Tool (Secondary)
```bash
dotnet run --project src/DockerDoctor.Mcp
```

### 8.3 MCP Client Configuration
```toml
[mcp_servers.docker-doctor]
command = "docker"
args = ["run", "-i", "--rm", "-v", "/var/run/docker.sock:/var/run/docker.sock", "docker-doctor-mcp"]
```

## 9. Key Use Cases

1. **Container restart loop diagnosis** — Why is my container restarting?
2. **App-to-database connectivity** — Can service `app` reach `db:5432`?
3. **DNS vs TCP vs app-layer failure differentiation** — Is it DNS, network, or app?
4. **Compose stack discovery** — What's running and how is it wired?
5. **Health validation after changes** — Is everything healthy after restart?
6. **Origin/base-URL mismatch detection** — Are environment URLs correct?
7. **Network misconfiguration detection** — Stale bridge endpoints?
8. **Summarizing repeated errors** — What are the top error patterns?
9. **Safe service recreation** — Recreate one service without affecting others
10. **Post-fix verification** — Confirm the fix actually worked

## 10. Product Goals

- Reduce token usage for Docker troubleshooting by **≥60%** vs raw CLI
- Reduce average tool calls needed to diagnose a stack issue
- Provide **evidence-based root-cause suggestions** rather than raw output
- Support both **read-only diagnostics** and **safe remediation**
- Standardize Docker troubleshooting patterns for AI agents

## 11. Non-Goals (v1)

- Kubernetes support
- Podman support
- SSH/remote host support
- Full log aggregation
- Automatic destructive remediation
- Vendor-specific cloud features

## 12. Design Decisions

| Decision | Choice | Rationale |
|----------|--------|-----------|
| Docker access | Docker.DotNet SDK | Structured, no shell parsing, safer |
| Mutation scope | Only `stack_recreate_component` | Minimal mutating surface in v1 |
| Packaging | Docker image first | Most portable, Docker socket mount |
| Schema stability | Versioned from day one | `schema_version: "1.0"` in every response |
| Plugin hosting | Assembly scanning via `IDomainAdapter` | Easy to extend, discoverable at startup |
| Secret handling | Regex-based post-processing | Applied as middleware, not per-tool |

## 13. Project Structure

```
docker-doctor-mcp/
├── docker-doctor-mcp.sln
├── Dockerfile
├── README.md
├── AGENTS.md
├── app-requirements-final.md
├── src/
│   ├── DockerDoctor.Core/
│   │   ├── Abstractions/          (IDockerAccessLayer, IDomainAdapter, ISecretRedactor)
│   │   ├── Enums/                 (Severity, HealthStatus, ConnectivityStatus, SafetyLevel)
│   │   └── Models/                (Response DTOs, domain models)
│   ├── DockerDoctor.Infrastructure/
│   │   ├── Adapters/              (PostgresAdapter, NginxAdapter, RedisAdapter)
│   │   ├── Docker/                (DockerAccessLayer, DockerClientFactory, ComposeFileParser)
│   │   ├── Extensions/            (DI registration)
│   │   └── Security/              (SecretRedactor)
│   └── DockerDoctor.Mcp/
│       ├── Middleware/             (SecretRedactionMiddleware)
│       ├── Tools/                  (10 MCP tool classes)
│       └── Program.cs             (Entry point, stdio transport)
└── tests/
    └── DockerDoctor.Tests/
        ├── Infrastructure/         (SecretRedactor tests)
        ├── Models/                 (Response model tests)
        └── Tools/                  (Tool tests with mocked IDockerAccessLayer)
```

## 14. Implementation Roadmap

### Phase 1: Foundation
- [x] Project structure and solution setup
- [x] Core models and abstractions
- [x] Infrastructure stubs (Docker access layer, adapters, security)
- [x] MCP tool stubs with correct signatures
- [x] Test project with initial tests

### Phase 2: Core Tools
- [x] Implement `DockerAccessLayer` with Docker.DotNet SDK
- [x] Implement `ComposeFileParser` with YamlDotNet
- [x] Implement `docker_host_summary` tool
- [x] Implement `stack_discover` tool
- [x] Implement `stack_health_summary` tool

### Phase 3: Diagnostics
- [x] Implement log error clustering (`stack_recent_errors`)
- [x] Implement connectivity matrix (`stack_connectivity_matrix`)
- [x] Implement HTTP probe (`stack_http_probe`)
- [x] Implement config summary (`stack_config_summary`)

### Phase 4: Intelligence
- [x] Implement validation rules engine (`stack_validate`)
- [x] Implement fix suggestion engine (`stack_fix_suggestions`)
- [x] Implement safe recreate with dry-run (`stack_recreate_component`)
- [x] Wire up secret redaction middleware end-to-end

### Phase 5: Polish
- [ ] Integration tests with Docker-in-Docker
- [x] Token budget tracking and reporting
- [x] Domain adapter implementations (Postgres, Nginx, Redis)
- [x] Docker image build and publishing
- [x] Documentation and examples
- [x] `stack_diff` drift diagnostics
- [x] `stack_timeline` lightweight incident history
- [x] `stack_smoke_test` post-change verification

## 15. Current Implementation Notes

- `docker_host_summary` reports daemon availability and attempts to read Docker Compose version when available.
- `stack_health_summary` includes running state, classification, ports, restart counts, and exit code context.
- `stack_connectivity_matrix` exposes DNS/TCP outcome details plus `likely_layer`.
- `stack_http_probe` supports optional method and header overrides for origin and host diagnostics.
- `stack_validate` combines service health, recent error patterns, dependency connectivity, and lightweight HTTP probing.
- `stack_fix_suggestions` includes confidence values and connectivity-driven remediation hints.
- `stack_diff` compares compose intent with runtime state using discovered compose files and current service metadata.
- `stack_timeline` extracts recent service start, restart, warning, lifecycle, and error events into a compact sequence.
- `stack_smoke_test` provides a single fast pass/degraded/fail verdict after changes or recreates.
