

# Docker Doctor MCP — C# Implementation Plan & Suggestions

> Archived planning document: this file contains design ideas and stretch suggestions, not the authoritative shipped feature list. See `README.md` and `docs/app-requirements-final.md` for the current implementation surface.

Based on the full `app-requirements.md`, here's a comprehensive plan for building **`docker-doctor-mcp`** in C#, plus my suggestions to improve and complete the design.

---

## 🏗️ Recommended C# Tech Stack

| Layer | Technology | Why |
|---|---|---|
| Runtime | .NET 8+ (LTS) | Cross-platform, fast startup, AOT-ready |
| MCP Protocol | `ModelContextProtocol` SDK (official C# SDK) | First-class MCP support |
| Docker Access | `Docker.DotNet` NuGet | Native Docker Engine API — no shell parsing |
| Compose Parsing | `YamlDotNet` | Read `docker-compose.yml` files directly |
| JSON Output | `System.Text.Json` | Fast, low-alloc structured output |
| Logging | `Serilog` or `Microsoft.Extensions.Logging` | Structured internal logging |
| Testing | `xUnit` + `Testcontainers` | Integration tests with real Docker |
| Packaging | Single-file / Docker image / `dotnet tool` | Easy distribution |

---

## 📐 Architecture (5-Layer, per lines ~721–733)

┌──────────────────────────────────────────┐
│           MCP Tool Interface             │  ← Tool definitions, JSON schemas
├──────────────────────────────────────────┤
│         Diagnostics Engine               │  ← Log clustering, connectivity matrix,
│                                          │     root cause inference, scoring
├──────────────────────────────────────────┤
│         Runtime Model Builder            │  ← Stack graph, dependency map,
│                                          │     health classification
├──────────────────────────────────────────┤
│       Safety & Remediation Engine        │  ← Read/mutating/destructive classification,
│                                          │     secret redaction, dry-run support
├──────────────────────────────────────────┤
│         Docker Access Layer              │  ← Docker.DotNet + YamlDotNet
│         (no raw shell calls)             │     Compose file parser
└──────────────────────────────────────────┘


---

## 🧩 Project Structure

DockerDoctorMcp/
├── src/
│   ├── DockerDoctor.Core/              # Domain models, enums, interfaces
│   │   ├── Models/
│   │   │   ├── StackIdentity.cs
│   │   │   ├── ServiceHealth.cs
│   │   │   ├── ConnectivityResult.cs
│   │   │   ├── LogPattern.cs
│   │   │   ├── HttpProbeResult.cs
│   │   │   └── HostSummary.cs
│   │   ├── Enums/
│   │   │   ├── HealthClassification.cs  # Healthy/Degraded/Unhealthy/CrashLooping
│   │   │   ├── FailureLayer.cs          # DNS/TCP/App/Config
│   │   │   ├── ToolSafetyLevel.cs       # ReadOnly/Mutating/Destructive
│   │   │   └── OutputVerbosity.cs       # Compact/Standard/Verbose
│   │   └── Interfaces/
│   │       ├── IDockerAccessLayer.cs
│   │       ├── IRuntimeModelBuilder.cs
│   │       ├── IDiagnosticsEngine.cs
│   │       ├── ISafetyEngine.cs
│   │       └── IDomainAdapter.cs        # Future plugin point
│   │
│   ├── DockerDoctor.Docker/            # Docker Access Layer
│   │   ├── DockerClientFactory.cs
│   │   ├── ContainerInspector.cs
│   │   ├── ComposeFileParser.cs        # YamlDotNet-based
│   │   ├── LogCollector.cs
│   │   ├── NetworkInspector.cs
│   │   └── ExecRunner.cs               # For DNS/TCP probes inside containers
│   │
│   ├── DockerDoctor.Diagnostics/       # Diagnostics Engine
│   │   ├── LogClusterer.cs             # Dedup + pattern extraction
│   │   ├── ConnectivityProber.cs       # DNS → TCP → HTTP layered checks
│   │   ├── HealthClassifier.cs         # Per-service + stack-level
│   │   ├── RootCauseInferrer.cs        # Evidence-backed suggestions
│   │   ├── DependencyGraphBuilder.cs
│   │   └── HttpProber.cs               # Origin-aware HTTP validation
│   │
│   ├── DockerDoctor.Safety/            # Safety & Remediation
│   │   ├── SecretRedactor.cs           # Regex-based env/token masking
│   │   ├── SafetyClassifier.cs         # Read/Mutating/Destructive tags
│   │   ├── RemediationExecutor.cs      # Restart, recreate (guarded)
│   │   └── DryRunSimulator.cs          # Preview what would happen
│   │
│   ├── DockerDoctor.Mcp/              # MCP Tool Interface (entry point)
│   │   ├── Program.cs
│   │   ├── Tools/
│   │   │   ├── DockerHostSummaryTool.cs
│   │   │   ├── StackDiscoverTool.cs
│   │   │   ├── StackHealthSummaryTool.cs
│   │   │   ├── StackRecentErrorsTool.cs
│   │   │   ├── StackConnectivityMatrixTool.cs
│   │   │   ├── StackHttpProbeTool.cs
│   │   │   ├── StackConfigSummaryTool.cs
│   │   │   ├── StackRecreateTool.cs
│   │   │   ├── StackFixSuggestionsTool.cs
│   │   │   └── StackValidateTool.cs
│   │   └── OutputFormatters/
│   │       ├── CompactFormatter.cs
│   │       ├── StandardFormatter.cs
│   │       └── VerboseFormatter.cs
│   │
│   └── DockerDoctor.Adapters/          # Future domain adapters
│       ├── PostgresAdapter.cs
│       ├── NginxAdapter.cs
│       └── GenericWebAppAdapter.cs
│
├── tests/
│   ├── DockerDoctor.UnitTests/
│   └── DockerDoctor.IntegrationTests/  # Testcontainers-based
│
├── Dockerfile
├── docker-doctor-mcp.sln
└── README.md


---

## 🔧 Core Tool Implementations (Skeleton)

### `Program.cs` — MCP Server Entry Point

```csharp
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

var builder = McpServerBuilder.CreateStdio(args);

// Register services
builder.Services.AddSingleton<IDockerAccessLayer, DockerAccessLayer>();
builder.Services.AddSingleton<IRuntimeModelBuilder, RuntimeModelBuilder>();
builder.Services.AddSingleton<IDiagnosticsEngine, DiagnosticsEngine>();
builder.Services.AddSingleton<ISafetyEngine, SafetyEngine>();

// Register all tools
builder.AddTools(typeof(Program).Assembly);

var server = builder.Build();
await server.RunAsync();
```

### Example: `StackHealthSummaryTool.cs`

```csharp
[McpTool("stack_health_summary",
    Description = "Concise health/state summary per stack. " +
    "Returns per-service status, restart counts, health classification, " +
    "and stack-level overall status with suspected failing services.")]
public class StackHealthSummaryTool
{
    private readonly IRuntimeModelBuilder _modelBuilder;
    private readonly IDiagnosticsEngine _diagnostics;

    public StackHealthSummaryTool(
        IRuntimeModelBuilder modelBuilder,
        IDiagnosticsEngine diagnostics)
    {
        _modelBuilder = modelBuilder;
        _diagnostics = diagnostics;
    }

    [McpToolMethod]
    public async Task<StackHealthResponse> ExecuteAsync(
        [McpParameter(Description = "Stack/project name, compose dir, or container hint")]
        string stackIdentifier,

        [McpParameter(Description = "Output verbosity: compact | standard | verbose",
                       Required = false)]
        string verbosity = "compact")
    {
        var stack = await _modelBuilder.ResolveStackAsync(stackIdentifier);
        var services = await _diagnostics.ClassifyHealthAsync(stack);

        var failingServices = services
            .Where(s => s.Classification
                is HealthClassification.Unhealthy
                or HealthClassification.CrashLooping)
            .ToList();

        return new StackHealthResponse
        {
            StackName = stack.ProjectName,
            OverallStatus = failingServices.Any() ? "degraded" : "healthy",
            Services = services.Select(s => new ServiceHealthSummary
            {
                Name = s.ServiceName,
                State = s.RunningState,
                Health = s.HealthCheckStatus,
                Classification = s.Classification.ToString().ToLowerInvariant(),
                RestartCount = s.RestartCount,
                LastExitCode = s.LastExitCode,
                ExposedPorts = s.ExposedPorts,
                LastStartedAt = s.StartedAt
            }).ToList(),
            SuspectedFailingServices = failingServices
                .Select(f => f.ServiceName).ToList(),
            TopBlockers = _diagnostics.InferTopBlockers(services),
            Confidence = failingServices.Any() ? "high" : "n/a"
        };
    }
}
```

### Example: `StackConnectivityMatrixTool.cs`

```csharp
[McpTool("stack_connectivity_matrix",
    Description = "Tests service-to-service and host-to-service reachability. " +
    "Distinguishes DNS, TCP, and application layer failures.")]
public class StackConnectivityMatrixTool
{
    private readonly IDockerAccessLayer _docker;
    private readonly IDiagnosticsEngine _diagnostics;

    public StackConnectivityMatrixTool(
        IDockerAccessLayer docker,
        IDiagnosticsEngine diagnostics)
    {
        _docker = docker;
        _diagnostics = diagnostics;
    }

    [McpToolMethod]
    public async Task<ConnectivityMatrixResponse> ExecuteAsync(
        [McpParameter(Description = "Stack identifier")]
        string stackIdentifier,

        [McpParameter(Description = "Source services to test from (optional, defaults to all)",
                       Required = false)]
        string[]? sources = null,

        [McpParameter(Description = "Target services/ports to test (optional)",
                       Required = false)]
        string[]? targets = null)
    {
        var stack = await _docker.ResolveStackAsync(stackIdentifier);
        var results = new List<ConnectivityResult>();

        foreach (var (source, target) in stack.GetServicePairs(sources, targets))
        {
            // Layer 1: DNS
            var dns = await _diagnostics.ProbeDnsAsync(source, target);

            // Layer 2: TCP (only if DNS resolved)
            var tcp = dns.Resolved
                ? await _diagnostics.ProbeTcpAsync(source, target)
                : null;

            // Layer 3: Protocol hint (only if TCP succeeded)
            var proto = tcp?.Reachable == true
                ? await _diagnostics.ProbeProtocolAsync(source, target)
                : null;

            results.Add(new ConnectivityResult
            {
                Source = source.ServiceName,
                Target = target.ServiceName,
                TargetPort = target.Port,
                Resolves = dns.Resolved,
                TargetIp = dns.ResolvedIp,
                TcpReachable = tcp?.Reachable,
                FailureMode = ClassifyFailure(dns, tcp, proto),
                LikelyLayer = InferLayer(dns, tcp, proto),
                Evidence = BuildEvidence(dns, tcp, proto)
            });
        }

        return new ConnectivityMatrixResponse
        {
            StackName = stack.ProjectName,
            Matrix = results,
            Summary = _diagnostics.SummarizeConnectivity(results),
            SuspectedRootCauses = _diagnostics.InferConnectivityCauses(results)
        };
    }
}
```

---

## 💡 My Suggestions & Improvements

These go **beyond** what the requirements doc specifies but align with its goals:

### 1. 🧠 Add `confidence` + `evidence` to EVERY response

The doc mentions this in several places (lines ~572–599). Make it a **base class**:

```csharp
public abstract class DiagnosticResponse
{
    public required string Summary { get; init; }
    public required string Status { get; init; }          // healthy | degraded | error
    public string? Confidence { get; init; }               // high | medium | low
    public List<string> Evidence { get; init; } = [];
    public List<string> RecommendedNextSteps { get; init; } = [];
    public bool SafeToRetry { get; init; } = true;
    public string Verbosity { get; init; } = "compact";   // what level was used
}
```

Every tool response inherits this → agents always get a predictable shape.

### 2. 🔒 Secret Redaction as Middleware

Don't leave this to each tool. Build it as a **post-processing pipeline**:

```csharp
public class SecretRedactor
{
    private static readonly Regex[] Patterns = [
        new(@"(?i)(password|secret|token|api_key|conn\w*string)\s*[=:]\s*\S+"),
        new(@"(?i)Bearer\s+[A-Za-z0-9\-._~+/]+=*"),
        new(@"postgres://\w+:\S+@"),
        new(@"mysql://\w+:\S+@"),
    ];

    public string Redact(string input)
    {
        foreach (var p in Patterns)
            input = p.Replace(input, m => m.Groups[1].Value + "=***REDACTED***");
        return input;
    }
}
```

### 3. 📊 Add `stack_diff` Tool (Not in Requirements, But Valuable)

Compare current runtime state vs. compose file expectations:

```csharp
[McpTool("stack_diff",
    Description = "Compares running state against docker-compose.yml. " +
    "Detects drift: missing containers, changed env, port mismatches, " +
    "image version differences.")]
```

This catches the common "I changed the compose file but forgot to `docker compose up -d`" scenario.

### 4. 🔄 Add `stack_timeline` Tool

A lightweight event timeline combining:
- Container start/stop/restart events
- Health check transitions
- OOM kills
- Recent error timestamps

```csharp
public class TimelineEvent
{
    public DateTime Timestamp { get; init; }
    public string Service { get; init; }
    public string EventType { get; init; }    // started | stopped | oom_killed | health_changed
    public string Detail { get; init; }
}
```

Massive token saver — agents get temporal context in one call instead of parsing raw `docker events` + `docker logs` separately.

### 5. 🧩 Plugin Architecture with `IDomainAdapter`

Per lines ~481–503, make adapters discoverable:

```csharp
public interface IDomainAdapter
{
    string Name { get; }                           // "postgres", "nginx", "redis"
    bool CanHandle(ServiceInfo service);           // detect by image name, ports, etc.
    Task<AdapterInsight> AnalyzeAsync(ServiceInfo service, DiagnosticContext ctx);
}

// Auto-discovery at startup
builder.Services.AddDomainAdapters(typeof(Program).Assembly);
```

This lets future contributors add things like:
- **Postgres adapter**: checks `pg_isready`, connection pool health, slow query logs
- **Nginx adapter**: validates config syntax, detects upstream failures
- **Redis adapter**: checks memory usage, connected clients

### 6. 📉 Token Budget Tracking

Add an internal token estimator to responses:

```csharp
public class ResponseMetadata
{
    public int EstimatedTokens { get; init; }      // rough token count of this response
    public int RawEquivalentTokens { get; init; }  // what raw CLI output would cost
    public double TokenSavingsPercent { get; init; }
}
```

This directly measures the **~60% token reduction goal** (line ~80) and lets users see the value.

### 7. 🛡️ Dry-Run Mode for Mutating Tools

Per safety requirements (lines ~507–537):

```csharp
[McpParameter(Description = "Preview what would happen without executing",
               Required = false)]
bool dryRun = false
```

When `dryRun = true`, `stack_recreate_component` returns what it *would* do (stop X, remove Y, recreate Z) without doing it.

---

## 📦 Packaging & Distribution

```bash
# Option 1: dotnet tool (easiest for devs)
dotnet pack
dotnet tool install --global DockerDoctorMcp

# Option 2: Docker image (most portable)
docker build -t docker-doctor-mcp .
docker run -i --rm -v /var/run/docker.sock:/var/run/docker.sock docker-doctor-mcp

# Option 3: Native AOT single binary (fastest startup)
dotnet publish -c Release -r linux-x64 --self-contained /p:PublishAot=true
```

### Codex CLI Config (`~/.codex/config.toml`)

```toml
[mcp_servers.docker-doctor]
command = "docker"
args = [
    "run", "-i", "--rm",
    "-v", "/var/run/docker.sock:/var/run/docker.sock",
    "docker-doctor-mcp"
]
```

Or if installed as a `dotnet tool`:

```toml
[mcp_servers.docker-doctor]
command = "docker-doctor-mcp"
args = []
```

---

## ✅ MVP Checklist (per lines ~753–767)

| # | Tool | Priority | Safety |
|---|---|---|---|
| 1 | `docker_host_summary` | MVP | 🟢 Read-only |
| 2 | `stack_discover` | MVP (minimum) | 🟢 Read-only |
| 3 | `stack_health_summary` | MVP (minimum) | 🟢 Read-only |
| 4 | `stack_recent_errors` | MVP (minimum) | 🟢 Read-only |
| 5 | `stack_connectivity_matrix` | MVP (minimum) | 🟢 Read-only |
| 6 | `stack_http_probe` | MVP | 🟢 Read-only |
| 7 | `stack_config_summary` | MVP | 🟢 Read-only |
| 8 | `stack_validate` | MVP (minimum) | 🟢 Read-only |
| 9 | `stack_fix_suggestions` | MVP | 🟢 Read-only |
| 10 | `stack_recreate_component` | MVP | 🟡 Mutating |
| +1 | `stack_diff` *(my addition)* | Post-MVP | 🟢 Read-only |
| +2 | `stack_timeline` *(my addition)* | Post-MVP | 🟢 Read-only |

---

## Open Design Decisions (per lines ~828–839)

For C# specifically, my recommendations:

| Question | My Recommendation |
|---|---|
| Docker CLI vs SDK? | **`Docker.DotNet` SDK** — structured, no shell parsing, safer |
| Mutation in v1? | Yes, but **only `stack_recreate_component`** with dry-run default |
| Packaging model? | Docker image first, `dotnet tool` second |
| Schema stability? | Version tool schemas from day one (`"schema_version": "1.0"`) |
| Plugin hosting? | Assembly scanning via `IDomainAdapter` interface |

---

Want me to drill deeper into any specific tool (full JSON schema, detailed implementation, test strategy), or start writing the actual `Docker.DotNet` access layer code?