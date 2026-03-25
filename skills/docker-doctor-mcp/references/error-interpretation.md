# Docker Doctor — Error Interpretation Guide

Reference for interpreting common Docker error signals and mapping them to the right tool.

## Container State Signals

| State | Meaning | Next Tool |
|-------|---------|-----------|
| `Restarting` + high `restart_count` | Crash loop — app fails on startup | `stack_recent_errors` |
| `Exited (0)` | Graceful shutdown or one-shot container | Check if `restart: always` is set via `stack_config_summary` |
| `Exited (1)` | Application error on startup | `stack_recent_errors` |
| `Exited (137)` | OOM killed (`SIGKILL`) | Check memory limits in `stack_config_summary` |
| `Exited (143)` | `SIGTERM` — normal stop | Usually expected; verify via `stack_health_summary` |
| `Created` but not `Running` | Dependency not ready or entrypoint failure | `stack_validate`, then `stack_recent_errors` |

## Connectivity Failure Signals

| `stack_connectivity_matrix` status | Root cause | Next step |
|------------------------------------|------------|-----------|
| `DnsFailure` | Services not on same network, or service name typo | `stack_config_summary` → check networks |
| `HostUnreachable` | Route or bridge path is broken before the TCP handshake | `stack_validate` → inspect network attachment and host reachability |
| `TcpRefused` | Target not listening — wrong port or service not started | `stack_health_summary` + `stack_config_summary` → check ports |
| `TcpTimeout` | Firewall, wrong IP, or isolated network path | `stack_validate` → check network config |
| `Reachable` | Network is fine — issue is app-layer | `stack_http_probe` or `stack_recent_errors` |

## HTTP Probe Signals

| Signal | Likely cause | Next step |
|--------|--------------|-----------|
| `Connection refused` | Service not listening on the probed port | `stack_health_summary` → is it running? |
| `4xx` | App misconfiguration, auth, base URL, or CORS mismatch | Retry `stack_http_probe` with `hostHeader` or `originHeader`, then inspect `stack_recent_errors` |
| `5xx` | Application crash or upstream failure | `stack_recent_errors` for stack trace or dependency errors |
| `Timeout` | Service overloaded or hanging | `stack_health_summary` for restart counts + `stack_recent_errors` |

## Log Error Patterns

| Pattern | Likely cause |
|---------|--------------|
| `ECONNREFUSED` | Upstream service not reachable — use `stack_connectivity_matrix` |
| `FATAL: password authentication failed` | Wrong DB credentials — check env keys via `stack_config_summary` |
| `Name or service not known` | DNS failure — services are not on the same Docker network |
| `port already allocated` | Host port conflict — use `stack_validate` |
| `no space left on device` | Disk full — check `docker_host_summary` disk usage |
| `OOMKilled` | Memory pressure or limit exceeded — review compose resources |
