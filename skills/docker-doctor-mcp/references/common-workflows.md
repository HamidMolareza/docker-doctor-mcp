# Common Docker Doctor Workflows

## Quick Triage (≤3 tool calls)

```
docker_host_summary → stack_health_summary(project) → stack_fix_suggestions(project)
```

## Full Diagnostic (all tools)

```
docker_host_summary
  → stack_discover
  → stack_health_summary(project)
  → stack_recent_errors(project)
  → stack_connectivity_matrix(project)
  → stack_http_probe(url)
  → stack_config_summary(composeFile)
  → stack_validate(project)
  → stack_fix_suggestions(project)
  → stack_recreate_component(project, service, dryRun=true)
```

## Connectivity-focused

When the problem is "service A can't reach service B":

```
stack_connectivity_matrix(project)    → identify DNS/TCP failures
stack_config_summary(composeFile)     → check networks and depends_on
stack_validate(project)               → detect network misconfigs
```

## Post-deployment verification

After deploying or restarting:

```
stack_health_summary(project)    → all services healthy?
stack_http_probe(url)            → app endpoints responding?
stack_recent_errors(project)     → any new errors after deploy?
```
