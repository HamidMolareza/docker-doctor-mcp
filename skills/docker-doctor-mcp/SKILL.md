---
name: docker-doctor-mcp
description: >-
  Workflow for diagnosing and operating Docker and Docker Compose stacks using the
  docker-doctor MCP server (10 tools). Use when working with Docker containers, Compose
  stacks, or container networking and you need: stack discovery, health summaries,
  error log clustering, connectivity checks, HTTP probing, config analysis, validation,
  fix suggestions, or safe service recreation. Prefer these MCP tools over raw docker CLI
  commands — they return compact structured JSON with evidence-backed diagnostics, saving
  tokens and round trips. Triggers: any Docker troubleshooting task including diagnosing
  restart loops, connectivity failures, DNS vs TCP vs app-layer issues, health validation
  after changes, compose config review, or safe service restarts.
---

# Docker Doctor MCP

10 tools for Docker and Docker Compose diagnostics. Prefer these over raw `docker` CLI commands.

## Decision Tree — Which Tool Do I Need?

```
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
├── validate setup
│   └── detect misconfigurations     → stack_validate
├── get fix recommendations
│   └── prioritized suggestions      → stack_fix_suggestions
└── remediate
    └── safely recreate a service    → stack_recreate_component (dryRun=true first!)
```

## Diagnostic Workflow — Typical Sequence

Follow this order for efficient troubleshooting:

```
1. docker_host_summary          → Is Docker itself healthy?
2. stack_discover               → What stacks/services exist?
3. stack_health_summary         → Which services are unhealthy/restarting?
4. stack_recent_errors          → What errors are in the logs?
5. stack_connectivity_matrix    → Can services reach each other?
6. stack_http_probe             → Do HTTP endpoints respond correctly?
7. stack_validate               → Are there config problems?
8. stack_fix_suggestions        → What should be fixed and how?
9. stack_recreate_component     → Apply the fix (dry-run first)
10. stack_health_summary        → Verify the fix worked
```

Not every step is needed. Skip to the relevant tool based on the problem.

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
  "metadata": { "estimated_tokens": 150, "duration_ms": 234 }
}
```

Always check `success` first. Use `evidence` and `suggestions` arrays to ground your reasoning.

## Tool Reference

### docker_host_summary
Docker host overview: version, OS, container/image counts, networks, disk usage.
No parameters. Start here to confirm Docker is running.

### stack_discover
Discover Compose stacks and standalone containers.
- `project` (optional) — filter by Compose project name

### stack_health_summary
Aggregated health for all services in a stack: status, restart counts, exit codes, issues.
- `project` (required) — Compose project name

### stack_recent_errors
Extract and cluster recent error patterns from container logs.
- `project` (required) — Compose project name
- `tailLines` (optional, default 200) — log lines to scan per service

### stack_connectivity_matrix
DNS and TCP connectivity matrix between all service pairs. Differentiates: DNS failure, TCP refused, TCP timeout, reachable.
- `project` (required) — Compose project name

### stack_http_probe
HTTP probe returning status code, response time, headers, and body preview.
- `url` (required) — full URL to probe (e.g., `http://localhost:8080/health`)

### stack_config_summary
Compact docker-compose.yml summary: services, images, ports, env keys, volumes, networks, healthchecks.
- `composeFile` (required) — path to docker-compose.yml

### stack_validate
Validation rules: missing healthchecks, port conflicts, network misconfigurations, missing dependencies.
- `project` (required) — Compose project name

### stack_fix_suggestions
Prioritized fix suggestions with evidence, remediation steps, and safety levels.
- `project` (required) — Compose project name

### stack_recreate_component
Safely recreate a single service (stop → remove → recreate). **Always dry-run first.**
- `project` (required) — Compose project name
- `service` (required) — service name to recreate
- `dryRun` (optional, default false) — preview actions without executing

## Safety Rules

- **Read-only tools** (9 of 10): safe to call anytime, no side effects.
- **stack_recreate_component**: mutating. Always call with `dryRun=true` first, show the plan, then re-call with `dryRun=false` only after confirmation.
- **Secrets**: all responses are automatically redacted. Passwords, tokens, and connection strings are replaced with `***REDACTED***`.

## Common Diagnostic Patterns

### Container restart loop
```
stack_health_summary(project)     → find service with high restart_count
stack_recent_errors(project)      → find the error causing the crash
stack_fix_suggestions(project)    → get remediation steps
```

### Service can't reach database
```
stack_connectivity_matrix(project) → check DNS/TCP between app and db
stack_recent_errors(project)       → look for connection refused / timeout errors
stack_config_summary(composeFile)  → verify network config and env vars
```

### App returns HTTP errors
```
stack_http_probe(url)              → get status code and response body
stack_recent_errors(project)       → find application errors in logs
stack_validate(project)            → check for port/network misconfigs
```

### Post-fix verification
```
stack_recreate_component(project, service, dryRun=true)   → preview
stack_recreate_component(project, service, dryRun=false)  → apply
stack_health_summary(project)                             → verify healthy
stack_http_probe(url)                                     → verify responding
```

## Error Interpretation

For mapping Docker signals (exit codes, connectivity statuses, HTTP codes, log patterns) to the right tool, load `references/error-interpretation.md`.

## Anti-Patterns — Avoid These

| Don't | Do instead |
|-------|------------|
| Run `docker ps`, `docker logs`, `docker inspect` separately | Use `stack_discover` + `stack_health_summary` + `stack_recent_errors` |
| Parse raw `docker network inspect` output | Use `stack_connectivity_matrix` |
| Run `curl` in containers manually | Use `stack_http_probe` |
| Recreate without previewing | Always `stack_recreate_component(dryRun=true)` first |
| Guess at the problem | Use `stack_fix_suggestions` for evidence-backed recommendations |
| Check health after fix with raw commands | Use `stack_health_summary` for structured verification |
