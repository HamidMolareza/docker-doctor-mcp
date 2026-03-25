---
name: docker-doctor-mcp
description: >-
  Workflow for diagnosing and operating Docker and Docker Compose stacks using the
  docker-doctor MCP server (13 tools). Use when working with Docker containers, Compose
  stacks, or container networking and you need: stack discovery, health summaries,
  error log clustering, connectivity checks, HTTP probing, config analysis, validation,
  fix suggestions, drift detection, incident timelines, smoke tests, or safe service
  recreation. Prefer these MCP tools over raw docker CLI commands — they return compact
  structured JSON with evidence-backed diagnostics, saving tokens and round trips.
  Triggers: any Docker troubleshooting task including diagnosing restart loops,
  connectivity failures, DNS vs TCP vs app-layer issues, health validation after
  changes, compose config review, drift analysis, or safe service restarts.
---

# Docker Doctor MCP

13 tools for Docker and Docker Compose diagnostics. Prefer these over raw `docker` CLI commands.

## Decision Tree — Which Tool Do I Need?

```text
I need to...
├── understand the Docker host       → docker_host_summary
├── discover what's running
│   ├── all stacks and services      → stack_discover
│   └── filter by project name       → stack_discover (project=...)
├── check health
│   └── all services in a stack      → stack_health_summary
├── find errors
│   └── clustered log errors         → stack_recent_errors
├── diagnose connectivity
│   ├── DNS/TCP between services     → stack_connectivity_matrix
│   └── HTTP endpoint probe          → stack_http_probe
├── review configuration
│   └── compact compose summary      → stack_config_summary
├── compare intent vs runtime
│   └── detect runtime drift         → stack_diff
├── inspect recent incident history
│   └── compact event timeline       → stack_timeline
├── validate setup
│   └── detect misconfigurations     → stack_validate
├── verify after a change
│   └── compact pass/fail verdict    → stack_smoke_test
├── get fix recommendations
│   └── prioritized suggestions      → stack_fix_suggestions
└── remediate
    └── safely recreate a service    → stack_recreate_component (dryRun=true first!)
```

## Diagnostic Workflow — Typical Sequence

```text
1. docker_host_summary          → Is Docker itself healthy?
2. stack_discover               → What stacks/services exist?
3. stack_health_summary         → Which services are unhealthy/restarting?
4. stack_recent_errors          → What errors are in the logs?
5. stack_timeline               → What happened most recently?
6. stack_connectivity_matrix    → Can services reach each other?
7. stack_http_probe             → Do HTTP endpoints respond correctly?
8. stack_validate               → Are there config or reachability problems?
9. stack_fix_suggestions        → What should be fixed and how?
10. stack_smoke_test            → Did the change actually help?
11. stack_recreate_component    → Apply the fix (dry-run first)
12. stack_health_summary        → Verify the fix worked
```

## Response Envelope

Every tool returns this structure:

```json
{
  "schema_version": "1.0",
  "tool": "tool_name",
  "success": true,
  "error": null,
  "data": { ... },
  "evidence": ["container X restarted 5 times in 10 minutes"],
  "suggestions": ["Add a healthcheck to service Y"],
  "secrets_redacted": true,
  "metadata": {
    "estimated_tokens": 150,
    "raw_equivalent_tokens": 800,
    "token_savings_percent": 81.25,
    "duration_ms": 234
  }
}
```

Always check `success` first. Use `evidence`, `suggestions`, and `metadata` to ground your reasoning.

## Tool Reference

### docker_host_summary
Docker host overview: daemon availability, engine version, compose version when available, OS, container/image counts, networks, volumes, and disk usage.
No parameters. Start here to confirm Docker is running.

### stack_discover
Discover Compose stacks and standalone containers.
- `project` (optional) — filter by Compose project name

### stack_health_summary
Aggregated health for all services in a stack.
Includes running state, health status, restart counts, exit codes, exposed ports, and service classification.
- `project` (required) — Compose project name

### stack_recent_errors
Extract and cluster recent error patterns from container logs.
- `project` (required) — Compose project name
- `tailLines` (optional, default `200`) — log lines to scan per service

### stack_connectivity_matrix
DNS and TCP connectivity matrix between relevant service pairs.
Differentiates `DnsFailure`, `TcpRefused`, `TcpTimeout`, `HostUnreachable`, and `Reachable`, and returns `likely_layer` hints.
- `project` (required) — Compose project name

### stack_http_probe
HTTP probe returning status code, response time, headers, body preview, and interpretation hints.
- `url` (required) — full URL to probe, for example `http://localhost:8080/health`
- `method` (optional, default `GET`) — HTTP method override
- `hostHeader` (optional) — `Host` header override for reverse-proxy or virtual-host checks
- `originHeader` (optional) — `Origin` header override for CORS and origin-sensitive checks

### stack_config_summary
Compact `docker-compose.yml` summary: services, images, ports, env keys, volumes, networks, restart policy, and healthchecks.
- `composeFile` (required) — path to the compose file

### stack_validate
Validation rules for service health, missing healthchecks, port conflicts, dependency connectivity, recent log errors, and lightweight HTTP reachability.
- `project` (required) — Compose project name

### stack_diff
Detect drift between compose-file intent and runtime state.
Highlights missing or extra services, image drift, port drift, network drift, dependency drift, and missing healthchecks at runtime.
- `project` (required) — Compose project name

### stack_timeline
Compact recent event timeline using service metadata and recent logs.
Includes starts, restarts, warnings, lifecycle hints, and errors.
- `project` (required) — Compose project name
- `tailLines` (optional, default `80`) — recent log lines to inspect per service
- `maxEvents` (optional, default `20`) — maximum returned timeline events

### stack_smoke_test
Compact post-change verification across stack health, dependency connectivity, and likely HTTP endpoints.
- `project` (required) — Compose project name

### stack_fix_suggestions
Prioritized fix suggestions with evidence, remediation steps, safety levels, and confidence.
- `project` (required) — Compose project name

### stack_recreate_component
Safely recreate a single service (`stop → remove → recreate`). Always run with `dryRun=true` first.
- `project` (required) — Compose project name
- `service` (required) — service name to recreate
- `dryRun` (optional, default `false`) — preview actions without executing

## Safety Rules

- **Read-only tools** (9 of 10): safe to call anytime, no side effects.
- **`stack_recreate_component`**: mutating. Always call with `dryRun=true` first, show the plan, then re-call with `dryRun=false` only after confirmation.
- **Secrets**: all responses are automatically redacted. Passwords, tokens, and connection strings are replaced with `***REDACTED***`.

## Common Diagnostic Patterns

### Container restart loop
```text
stack_health_summary(project)     → find service with high restart_count
stack_recent_errors(project)      → find the error causing the crash
stack_fix_suggestions(project)    → get remediation steps
```

### Service can't reach database
```text
stack_connectivity_matrix(project) → check DNS/TCP between app and db
stack_recent_errors(project)       → look for connection refused / timeout errors
stack_config_summary(composeFile)  → verify network config and env vars
```

### App returns HTTP errors
```text
stack_http_probe(url, method?, hostHeader?, originHeader?) → inspect app-layer behavior
stack_recent_errors(project)                               → find application errors in logs
stack_validate(project)                                    → check config and reachability issues
```

### Post-fix verification
```text
stack_smoke_test(project)                                  → quick pass/degraded/fail verdict
stack_recreate_component(project, service, dryRun=true)   → preview
stack_recreate_component(project, service, dryRun=false)  → apply
stack_health_summary(project)                             → verify healthy
stack_http_probe(url)                                     → verify responding
```

## Error Interpretation

For mapping Docker signals such as exit codes, connectivity states, HTTP codes, and log patterns to the right tool, load `references/error-interpretation.md`.

## Anti-Patterns — Avoid These

| Don't | Do instead |
|-------|------------|
| Run `docker ps`, `docker logs`, `docker inspect` separately | Use `stack_discover` + `stack_health_summary` + `stack_recent_errors` |
| Parse raw `docker network inspect` output | Use `stack_connectivity_matrix` |
| Run `curl` in containers manually | Use `stack_http_probe` |
| Recreate without previewing | Always `stack_recreate_component(dryRun=true)` first |
| Guess at the problem | Use `stack_fix_suggestions` for evidence-backed recommendations |
| Check health after fix with raw commands | Use `stack_health_summary` for structured verification |
