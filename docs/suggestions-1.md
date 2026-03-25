# Docker Doctor MCP — Product Requirements

> Archived planning document: this file captures early product intent and brainstorming. The current implemented contract is described in `README.md` and `docs/app-requirements-final.md`.

## 1. Document Purpose

This document defines the product requirements for **`docker-doctor-mcp`**, a public Model Context Protocol (MCP) server focused on Docker and Docker Compose diagnostics, health analysis, connectivity verification, and operator-safe remediation support.

The intended audience includes:

- Product Owner
- Engineering Lead
- Backend/MCP engineers
- DevOps/SRE contributors
- AI agent integrators

This document is written from the Product Owner perspective and should be used as the baseline for planning, implementation, and delivery.

---

## 2. Product Vision

`docker-doctor-mcp` should provide a **structured, low-noise, token-efficient interface** for diagnosing and operating Docker-based application stacks across a broad range of public and private environments.

Instead of forcing an AI agent to run many shell commands such as:

- `docker ps`
- `docker logs`
- `docker inspect`
- `docker network inspect`
- `docker exec`
- `docker compose config`
- `curl`

the MCP should return **compact, evidence-backed summaries** and actionable diagnostics in a small number of calls.

The product should help agents and operators answer questions like:

- Why is my container restarting?
- Is this a DNS issue, a network issue, or an application issue?
- Can service `app` reach service `db` on port `5432`?
- Is the Docker network healthy?
- Is the app actually healthy, or only “running”?
- What is the safest next remediation step?

The product should be designed as a **general-purpose Docker diagnostics layer**, not as an app-specific tool. Specific incidents and troubleshooting sessions may inspire features, but the product must remain broadly useful across different stacks, industries, and user skill levels.

---

## 3. Problem Statement

Docker troubleshooting in AI-assisted workflows currently suffers from:

1. **High token cost** due to large raw logs and repeated shell output.
2. **Slow diagnosis** because evidence must be gathered across many commands.
3. **Weak structure** because Docker CLI output is optimized for humans, not AI tools.
4. **Repeated reasoning overhead** because agents must manually correlate:
   - compose config
   - container env
   - networks
   - logs
   - health checks
   - application HTTP behavior
5. **Unsafe or noisy operations** because remediation often requires ad hoc shell commands.

`docker-doctor-mcp` must reduce operational friction by turning Docker diagnostics into **structured MCP operations with built-in summarization and safety controls**.

---

## 4. Product Goals

### 4.1 Primary Goals

- Reduce token usage for Docker troubleshooting by at least **60%** versus raw shell-driven diagnosis for common scenarios.
- Reduce the average number of tool calls needed to diagnose a stack issue.
- Provide **evidence-based root-cause suggestions** rather than raw output dumps.
- Support both **read-only diagnostics** and **safe remediation workflows**.
- Work well for AI agents and human operators.

### 4.2 Secondary Goals

- Standardize Docker troubleshooting patterns.
- Improve repeatability of diagnosis.
- Enable app-specific adapters in future versions.
- Make container health validation easier after changes.
- Be suitable for open-source/public adoption with clear documentation and stable tool contracts.

---

## 5. Non-Goals

The first release of `docker-doctor-mcp` should **not** aim to:

- Replace Docker Engine or Docker Compose CLI entirely.
- Manage Kubernetes workloads.
- Act as a full log aggregation platform.
- Perform destructive remediation automatically without explicit invocation.
- Cover every orchestration platform.
- Provide vendor-specific cloud management features in v1.

---

## 6. Target Users

### 6.1 Primary Users

- AI coding agents operating on local or remote developer machines
- DevOps engineers
- SREs
- Backend engineers maintaining Docker Compose applications

### 6.2 Secondary Users

- Support engineers
- Platform teams
- Individual developers running self-hosted applications
- Open-source contributors and maintainers
- Internal platform teams standardizing AI-assisted operations

---

## 7. Key Use Cases

The product must support these use cases especially well:

1. **Container restart loop diagnosis**
2. **App-to-database connectivity troubleshooting**
3. **DNS vs TCP vs application-layer failure differentiation**
4. **Compose stack discovery and dependency mapping**
5. **Health validation after restart or reconfiguration**
6. **Origin/base-URL mismatch detection for web apps**
7. **Network misconfiguration or stale bridge endpoint detection**
8. **Summarizing repeated errors across logs**
9. **Safe recreation of one service or an entire stack**
10. **Post-fix verification**

---

## 8. Product Scope

### 8.1 In Scope for v1

- Docker container discovery
- Docker Compose stack discovery
- Container and stack health summarization
- Log pattern extraction and clustering
- DNS/TCP/HTTP connectivity diagnostics
- Dependency-aware stack graphing
- Safe restart/recreate operations
- Compact remediation recommendations
- Structured JSON responses optimized for AI usage

### 8.2 Future Scope

- Podman support
- Kubernetes support
- SSH/remote host support
- Historical comparison of runtime state
- App-specific adapters such as:
  - database-backed applications
  - reverse-proxy-based web applications
  - CMS/blog platforms
  - message-broker-backed systems
  - stateful self-hosted applications

---

## 9. Product Principles

The product must follow these principles:

1. **Structured over raw**
2. **Summarized over verbose**
3. **Evidence-backed over speculative**
4. **Safe by default**
5. **Minimal token footprint**
6. **Operator clarity**
7. **Composable tools**

---

## 10. Functional Requirements

## 10.1 Core Tool Set

The MCP must provide the following tools in v1.

### A. `docker_host_summary`

**Purpose:** Return a compact summary of the Docker host state.

**Must include:**

- Docker daemon availability
- Engine version
- Compose version if available
- total containers
- running/stopped/restarting counts
- networks count
- volumes count
- disk usage summary if cheaply available

**Output requirements:**

- compact JSON
- no raw multi-page CLI output

---

### B. `stack_discover`

**Purpose:** Discover one logical application stack and its related resources.

**Inputs:**

- stack name, project name, compose directory, or container hint

**Must identify:**

- compose project name
- compose files used
- services
- containers
- networks
- named volumes
- bind mounts
- env file locations if discoverable

**Must return:**

- normalized stack identity
- dependency graph between services

---

### C. `stack_health_summary`

**Purpose:** Return a concise health and state summary for a stack.

**Must include per service/container:**

- running state
- health status if defined
- restart count if available
- exposed ports
- last start time
- last exit code if applicable
- health classification:
  - healthy
  - degraded
  - unhealthy
  - crash-looping
  - partially available

**Must include stack-level summary:**

- overall status
- suspected failing services
- top health blockers

---

### D. `stack_recent_errors`

**Purpose:** Summarize recent failure patterns across stack logs.

**Inputs:**

- stack identifier
- optional service filter
- optional time window
- optional line cap

**Must do:**

- collect recent logs
- cluster repeated messages
- return first seen / last seen / count
- extract likely error signatures
- identify top candidate causes

**Must avoid:**

- dumping large raw logs by default

**Optional output sections:**

- `patterns`
- `evidence`
- `suspected_root_causes`
- `raw_excerpt` only when requested

---

### E. `stack_connectivity_matrix`

**Purpose:** Diagnose service-to-service and host-to-service reachability.

**Inputs:**

- stack identifier
- optional source service(s)
- optional target service(s)
- optional ports

**Must test where applicable:**

- container DNS resolution
- TCP reachability
- protocol-level result if supported

**Example outputs:**

- `resolves=true`
- `tcp_reachable=false`
- `failure_mode=host_unreachable`
- `target_ip=172.x.x.x`
- `likely_layer=container_network`

**This tool is critical.**

It must help distinguish:

- name resolution failures
- stale network endpoint failures
- connection refused
- timeout
- host unreachable
- origin mismatch vs actual app health

---

### F. `stack_http_probe`

**Purpose:** Validate HTTP behavior for app services.

**Inputs:**

- URL or service/port/path
- optional host header
- optional origin header
- optional method

**Must return:**

- HTTP status
- headers summary
- body summary
- app-health interpretation

**Must detect and explain common cases:**

- service is up but returns 401/403/404 by design
- invalid origin/base URL mismatch
- redirect loops
- reverse proxy mismatch

---

### G. `stack_config_summary`

**Purpose:** Return a compact summary of compose and runtime-relevant config.

**Must include:**

- image names
- restart policies
- environment variable keys
- bind mounts
- named volumes
- port mappings
- network attachments
- health checks
- depends_on

**Must not expose secrets by default.**

Secret values must be redacted unless explicitly requested and permitted.

---

### H. `stack_recreate_component`

**Purpose:** Perform a targeted safe recreate/restart workflow.

**Supported actions:**

- restart one service
- recreate one service
- recreate full stack

**Must support:**

- dry-run mode
- explicit confirmation requirement in MCP contract
- output of what changed
- post-action validation summary

**Safety requirement:**

This tool must never remove volumes or delete persistent data unless explicitly requested through a separate destructive tool.

---

### I. `stack_fix_suggestions`

**Purpose:** Provide prioritized remediation suggestions from observed evidence.

**Must return:**

- suspected issue categories
- confidence
- evidence list
- recommended next actions
- safety level for each action

**Example categories:**

- broken bridge network
- service healthy but origin mismatch
- DNS failure
- DB not ready
- crash-loop due to app startup dependency
- external dependency unreachable
- health check misconfiguration

---

### J. `stack_validate`

**Purpose:** Validate that a stack is healthy after a change.

**Must include:**

- container running state
- recent error check
- connectivity re-check
- HTTP probe if applicable
- concise pass/fail summary

---

## 10.2 Optional v1.1 Tool Set

These tools are highly desirable but not mandatory for first release:

### `log_pattern_extract`

- generic log clustering tool independent of stack logic

### `network_inspect_summary`

- normalized summary of one Docker network

### `container_exec_probe`

- safe read-only in-container diagnostic runner with allowlisted commands

### `stack_timeline`

- important recent events in chronological order

### `stack_compare_before_after`

- compare runtime health between two timestamps or two snapshots

---

## 11. Extensibility and Domain Adapter Requirements

The architecture must allow future adapters without redesigning the MCP.

### 11.1 Adapter Capability

The product should support optional stack-specific analyzers such as:

- `postgres_doctor`
- `mysql_doctor`
- `redis_doctor`
- `reverse_proxy_doctor`
- `http_app_doctor`
- `stateful_service_doctor`

### 11.2 Generic Adapter Expectations

Future domain adapters should be able to add:

- product-specific health heuristics
- framework-aware HTTP validation
- configuration sanity checks
- dependency-specific readiness validation
- known failure-pattern recognition
- platform-specific remediation suggestions

This is **future scope**, not required in the base v1, but the architecture must make it easy.

### 11.3 Plugin-Friendly Design

The base product should be designed so that domain analyzers can be added as:

- first-party built-in modules
- optional packages
- external plugins, if the implementation language/runtime permits

The public product should prefer extension patterns that do not require breaking the core MCP contract.

---

## 12. Security and Safety Requirements

### 12.1 Read vs Write Separation

All tools must be classified as:

- read-only
- mutating
- destructive

### 12.2 Default Safety Model

- Read-only tools should be safe by default.
- Mutating tools must require explicit invocation.
- Destructive actions must be split into separate tools and disabled by default.

### 12.3 Secret Handling

The MCP must:

- redact secret env values by default
- redact tokens, passwords, and connection strings when possible
- avoid returning full env dumps unless explicitly requested

### 12.4 Shell Safety

The implementation must avoid unsafe shell interpolation.

All Docker/Compose invocations should use structured argument calls where possible.

---

## 13. Token Efficiency Requirements

This product exists partly to reduce token usage, so token efficiency is a first-class requirement.

### 13.1 Must-Haves

- deduplicate repeated log lines
- summarize recurring errors as patterns
- return only top relevant evidence
- support compact mode by default
- provide raw output only when explicitly requested

### 13.2 Response Design

Default responses must:

- be short
- be structured
- include confidence and evidence
- avoid redundant context

### 13.3 Output Levels

Every major diagnostic tool should support response levels such as:

- `compact`
- `standard`
- `verbose`

Default should be `compact` or `standard`, never “dump everything”.

---

## 14. UX Requirements for AI Agents

The MCP must be easy for agents to use correctly.

### 14.1 Required UX Characteristics

- clear tool names
- predictable schemas
- deterministic fields where possible
- normalized severity labels
- normalized health labels
- normalized failure modes

### 14.2 Helpful Output Fields

Where applicable, tools should return:

- `summary`
- `status`
- `root_causes`
- `evidence`
- `recommended_next_steps`
- `confidence`
- `safe_to_retry`

### 14.3 Cross-Tool Compatibility

Outputs from one tool should be usable as inputs to another.

Example:

- `stack_discover` → `stack_health_summary`
- `stack_health_summary` → `stack_recent_errors`
- `stack_recent_errors` + `stack_connectivity_matrix` → `stack_fix_suggestions`
- `stack_recreate_component` → `stack_validate`

---

## 15. Platform and Compatibility Requirements

### 15.1 Supported Environments for v1

- Linux hosts first
- Docker Engine
- Docker Compose v2

### 15.2 Nice-to-Have

- macOS support
- Windows with WSL2 support

### 15.3 Assumptions

- Docker CLI is available to the MCP host process
- Docker daemon is reachable by the MCP process
- Required permissions are granted externally

---

## 15.4 Public Product Requirements

Because this is intended as a public/global project, the product must also support:

- clear installation guidance
- stable versioned tool schemas
- changelog discipline
- backwards compatibility expectations between minor releases
- example workflows for common Docker scenarios
- public-facing documentation for each tool
- transparent security and safety boundaries

Where breaking changes are unavoidable, the product should follow explicit versioning rules and migration guidance.

---

## 16. Operational Requirements

### 16.1 Performance

For common stacks, read-only tools should return within acceptable time:

- simple summary tools: near-interactive
- log summarization: a few seconds
- connectivity checks: a few seconds

The system should avoid unnecessarily expensive full-host scans.

### 16.2 Error Handling

All tools must return structured failure states such as:

- Docker daemon unavailable
- compose project not found
- permission denied
- service not running
- network test not supported

### 16.3 Observability

The MCP implementation should internally log:

- tool name
- latency
- failure class
- source of evidence used

This logging must avoid leaking secrets.

### 16.4 Documentation Requirements

The public project must ship with:

- getting-started documentation
- tool reference documentation
- example inputs/outputs
- safety model documentation
- troubleshooting guide for Docker permission and daemon access issues
- contribution guidelines for new analyzers/tools

---

## 17. Data Model Requirements

The product should normalize core entities:

- host
- stack
- service
- container
- network
- volume
- probe result
- log pattern
- remediation suggestion

Each should have stable identifiers where possible.

---

## 18. Implementation Guidance

These are product expectations, not strict engineering mandates:

- Prefer Docker SDK or structured CLI wrappers over fragile text parsing alone.
- Use normalized internal models, then render tool outputs from those models.
- Keep a modular design so adapters can be added later.
- Separate acquisition, analysis, and presentation layers.

Suggested internal layers:

1. Docker access layer
2. Runtime model builder
3. Diagnostics engine
4. Safety/remediation engine
5. MCP tool interface

For public adoption, the implementation should also favor:

- testable modules over tightly coupled command wrappers
- versioned contracts
- minimal environment assumptions
- maintainable packaging and release automation

---

## 19. Acceptance Criteria

The product will be considered acceptable for initial release when:

1. An agent can identify a stack and summarize its health in one tool call.
2. An agent can detect a service-to-service connectivity failure in one or two calls.
3. Repeated log failures are clustered and summarized rather than dumped.
4. A web service can be probed with origin-aware HTTP validation.
5. A targeted service recreate can be executed with explicit intent and validated afterward.
6. Secret values are redacted by default.
7. The output is meaningfully smaller and cleaner than raw Docker CLI output.
8. The tool contracts are documented clearly enough for external users to adopt without reading source code.
9. The product can be used for generic Docker stacks without any dependency on one specific application family.

---

## 20. MVP Definition

The MVP must include:

- `docker_host_summary`
- `stack_discover`
- `stack_health_summary`
- `stack_recent_errors`
- `stack_connectivity_matrix`
- `stack_http_probe`
- `stack_config_summary`
- `stack_recreate_component`
- `stack_fix_suggestions`
- `stack_validate`

If scope must be reduced, the absolute minimum diagnostic MVP is:

- `stack_discover`
- `stack_health_summary`
- `stack_recent_errors`
- `stack_connectivity_matrix`
- `stack_validate`

---

## 21. Risks

### 21.1 Product Risks

- Docker environments vary significantly between hosts.
- Log formats differ heavily by image/app.
- Some diagnoses still require app-specific knowledge.
- Mutating actions can be risky if not carefully constrained.

### 21.2 Mitigation

- normalize around common Docker primitives
- keep remediation conservative
- return evidence and confidence, not unsupported certainty
- design for future adapters
- publish clear documentation and compatibility guarantees

---

## 22. Future Roadmap

### Phase 1 — Core Diagnostics

- stack discovery
- health summary
- log summarization
- connectivity matrix

### Phase 2 — Safe Operations

- targeted restart/recreate
- post-fix validation
- richer HTTP probing

### Phase 3 — Specialized Intelligence

- database-focused diagnostics
- reverse proxy diagnostics
- generic web-application diagnostics
- stateful service diagnostics
- trend/snapshot comparison

### Phase 4 — Broader Runtime Support

- Podman
- remote hosts
- Kubernetes-oriented sibling product or extension

---

## 23. Open Questions

These questions should be resolved before implementation begins:

1. Should the MCP rely primarily on Docker CLI, Docker SDK, or a hybrid approach?
2. How much mutation capability should be included in v1?
3. Should remediation tools be included in the first release or deferred?
4. What is the policy for secret reveal under explicit user request?
5. How should remote Docker hosts be handled in future phases?
6. Should app-specific analyzers live in this repo or separate plugins?
7. What stability guarantee should be given for MCP tool schemas across releases?
8. What packaging and distribution model should be preferred for public adoption?

---

## 24. Product Summary

`docker-doctor-mcp` is intended to become the **default structured diagnostic layer for Docker stacks in AI-assisted workflows**.

Its success depends on:

- strong structured outputs
- low token cost
- high diagnostic value
- safe operational boundaries
- extensible architecture for future stack-specific intelligence

The MVP should prioritize the shortest path to **clear, evidence-based Docker diagnosis with minimal tool calls**.
