# Project map and dependency matrix

This document is the authoritative map of the modular `AgentMemoryMCP` .NET 11 solution. It supersedes the monolith-era layout (the former `AgentSession.MCP/` and `AgentSession.MCP.Tests/` roots no longer exist). The architecture is enforced at build time by `tests/AgentSession.MCP.ArchitectureTests` (see `ArchitecturePolicy.cs`).

## Final project map

| Project | Role | Owns |
| --- | --- | --- |
| `src/AgentSession.MCP.Core` | Stable core | `PlatformRequestContext`, errors, storage abstractions, dependency-operation tracking. References nothing. |
| `src/AgentSession.MCP.Session.Contracts` | Module contracts | Session lifecycle/coordination/resume request + result contracts, models. |
| `src/AgentSession.MCP.AgentMemory.Contracts` | Module contracts | Agent-memory request/result contracts, `MemoryRecord` and related models. |
| `src/AgentSession.MCP.Session` | Module implementation | Session activation, coordination, resume and checkpoint services. |
| `src/AgentSession.MCP.AgentMemory` | Module implementation | Canonical memory, curation, compaction, archive, semantic recall. |
| `src/AgentSession.MCP.Infrastructure` | Shared infrastructure | Options binding, canonical storage, observability telemetry wiring. |
| `src/AgentSession.MCP.Protocol` | MCP SDK adapter | The scoped `ProtocolAdapterPipeline`, capability catalog/authz/visibility filters, validation and error mapping, and the module-neutral `ProtocolRegistration` (`AddProtocolCore`). No tool surfaces live here. |
| `src/AgentSession.MCP.ServiceDefaults` | Shared ASP.NET defaults | Health endpoints, OpenTelemetry resource via `AddServiceDefaults`. |
| `src/Hosts/AgentSession.MCP.Hosting` | Shared hosting library | `StdioHostLauncher` (stdio transport + context/scopes bootstrap), `HostingOptions`, `StdioCapabilityRateLimiter`, `HostReadinessCheck`. |
| `src/Hosts/AgentSession.MCP.SessionHost` | Composition root (stdio) | `SessionTools` surface — 6 session tools. |
| `src/Hosts/AgentSession.MCP.MemoryHost` | Composition root (stdio) | `AgentMemoryTools` surface — 20 `memory_*` tools. |
| `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost` | Composition root (stdio) | `AspNetIntelligenceTools` surface (partials: `Api`/`Schema`/`Service`/`Testing`) — 45 api-db tools. |
| `tests/AgentSession.MCP.UnitTests` | Unit tests | Core/contracts/session unit coverage. |
| `tests/AgentSession.MCP.ContractTests` | Contract tests | The manifest baseline (Session + Memory surfaces) and protocol-pipeline bounds. |
| `tests/AgentSession.MCP.AspNetIntelligence.Tests` | Module tests | AspNetIntelligence service/DI/SQL-resolution coverage. |
| `tests/AgentSession.MCP.IntegrationTests` | Integration tests | Real stdio round-trip, canonical-storage, lock/coordinate, observability and env-gated collector suites. |
| `tests/AgentSession.MCP.ArchitectureTests` | Architecture tests | Enforces the allowed reference/package matrix and solution inventory. |
| `tests/AgentSession.MCP.TestWorker` | Test support | Separate process for cross-process lock/fault scenarios (not a test assembly). |
| `benchmarks/AgentSession.MCP.Benchmarks` | Benchmark | Measures `IDependencyOperationTracker` overhead only. |

## Allowed dependency matrix

Source: `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs` `AllowedProductionReferences`. The per-module stdio hosts (`*Host`) and the shared `Hosting` library are the only projects that may reference module implementations; modules and contracts reference only `Core` and their own contracts, with the single approved documented exception that `AgentSession.MCP.AspNetIntelligence` references `AgentSession.MCP.DatabaseQuery` and `AgentSession.MCP.DatabaseQuery.Contracts`.

| Project | May reference |
| --- | --- |
| `AgentSession.MCP.Core` | *(nothing)* |
| `AgentSession.MCP.Session.Contracts` | `AgentSession.MCP.Core` |
| `AgentSession.MCP.AgentMemory.Contracts` | `AgentSession.MCP.Core` |
| `AgentSession.MCP.AspNetIntelligence.Contracts` | `AgentSession.MCP.Core` |
| `AgentSession.MCP.Session` | `AgentSession.MCP.Core`, `AgentSession.MCP.Session.Contracts` |
| `AgentSession.MCP.AgentMemory` | `AgentSession.MCP.Core`, `AgentSession.MCP.AgentMemory.Contracts`, `Qdrant.Client` |
| `AgentSession.MCP.AspNetIntelligence` | `AgentSession.MCP.Core`, `AgentSession.MCP.AspNetIntelligence.Contracts`, `AgentSession.MCP.DatabaseQuery`, `AgentSession.MCP.DatabaseQuery.Contracts` *(single approved documented exception)* |
| `AgentSession.MCP.Infrastructure` | `AgentSession.MCP.Core` |
| `AgentSession.MCP.Protocol` | `AgentSession.MCP.Core` |
| `AgentSession.MCP.ServiceDefaults` | *(nothing)* |
| `AgentSession.MCP.Hosting` | `AgentSession.MCP.Core`, `AgentSession.MCP.Protocol`, `AgentSession.MCP.Infrastructure`, `AgentSession.MCP.ServiceDefaults` |
| `AgentSession.MCP.SessionHost` | `AgentSession.MCP.Core`, `AgentSession.MCP.Hosting`, `AgentSession.MCP.Protocol`, `AgentSession.MCP.Session`, `AgentSession.MCP.Session.Contracts`, `AgentSession.MCP.Infrastructure` |
| `AgentSession.MCP.MemoryHost` | `AgentSession.MCP.Core`, `AgentSession.MCP.Hosting`, `AgentSession.MCP.Protocol`, `AgentSession.MCP.AgentMemory`, `AgentSession.MCP.AgentMemory.Contracts`, `AgentSession.MCP.Infrastructure` |
| `AgentSession.MCP.AspNetIntelligenceHost` | `AgentSession.MCP.Core`, `AgentSession.MCP.Hosting`, `AgentSession.MCP.Protocol`, `AgentSession.MCP.AspNetIntelligence`, `AgentSession.MCP.AspNetIntelligence.Contracts`, `AgentSession.MCP.Infrastructure` |
| `AgentSession.MCP.DatabaseQuery.Contracts` | `AgentSession.MCP.Core` |
| `AgentSession.MCP.DatabaseQuery` | `AgentSession.MCP.Core`, `AgentSession.MCP.DatabaseQuery.Contracts` |
| `AgentSession.MCP.DatabaseQueryHost` | `AgentSession.MCP.Core`, `AgentSession.MCP.Hosting`, `AgentSession.MCP.Protocol`, `AgentSession.MCP.DatabaseQuery`, `AgentSession.MCP.DatabaseQuery.Contracts`, `AgentSession.MCP.Infrastructure` |

The `Protocol` project is the only MCP SDK (`ModelContextProtocol`) adapter and never references module implementations. `Core` references no ASP.NET/MCP/provider SDK. Any project reference outside this matrix is rejected by `EvaluateProjectEdge`/`EvaluateAssemblyEdge`; direct package ownership is enforced per role by `EvaluatePackageReferences`.

## Module ownership template

A module is the pair of a contracts project and an implementation project plus a registration extension. Follow this shape when adding a module:

```
src/Modules/<Name>/AgentSession.MCP.<Name>.Contracts/   # request/result contracts, models (→ Core only)
src/Modules/<Name>/AgentSession.MCP.<Name>/             # implementation services (→ Core + its Contracts)
src/Modules/<Name>/AgentSession.MCP.<Name>/DependencyInjection/<Name>ServiceCollectionExtensions.cs
```

Each module must:

1. Declare its capability contracts in `Contracts/Capabilities/*.cs`.
2. Register services through one `Add<Name>Module(IConfiguration)` extension that validates its options with `ValidateOnStart`.
3. Expose its MCP surface **in its own host** (`src/Hosts/AgentSession.MCP.<Name>Host/<Name>Tools.cs`), never in `Protocol` and never in a shared composition root.
4. Add its assembly and package set to `ArchitecturePolicy.AllowedProductionReferences` and the package-governance switch, and add a test to `ArchitectureTests`.

## Registration flow

Each stdio host (`src/Hosts/<Host>/Program.cs`) calls `StdioHostLauncher.RunAsync`, which:

1. `builder.AddServiceDefaults(serviceName)` — health checks + OpenTelemetry resource.
2. `builder.Services.AddOnuObservability(observabilityConfiguration)` + `mcp.WithOnuObservability(...)` — telemetry (exporter disabled by default; stdio-safe logging on).
3. Binds `HostingOptions` (shutdown timeout + rate limits), registers `StdioCapabilityRateLimiter` and the storage `HostReadinessCheck`.
4. Registers infrastructure + the single module via `AddAgentSessionInfrastructure` + `Add<Name>Module`.
5. `builder.Services.AddMcpServer().WithStreamServerTransport(...)`.
6. The host registers its own tools (`mcp.WithTools<<Name>Tools>()`) then `mcp.AddProtocolCore(expectedToolNames)` (pipeline + authorization/visibility filters + manifest assertion).

## Configuration reference

Environment variables use double underscores for nested keys (`Host__ShutdownTimeoutSeconds` → `Host:ShutdownTimeoutSeconds`).

| Section | Class / keys | Notes |
| --- | --- | --- |
| `Host` | `HostingOptions` | `ShutdownTimeoutSeconds` (1–300), `RateLimitPermitLimit`, `RateLimitQueueLimit`, `RateLimitWindowSeconds` (per-capability rate limiting). |
| `Repository` | `RepositoryOptions` | `Id` — required stable lowercase filesystem-safe identifier. |
| `SystemStorage` | `SystemStorageOptions` | `Root` — absolute local directory; default `%USERPROFILE%/.codex/AgentMemory`. |
| `Memory:Limits` | `ManagedStorageOptions` | `MaxRecordBytes`, `MaxMutationBatch`, `MaxRecallResults`, `MaxArchiveCompressedBytes`. |
| `OnuObservability` | package options | `ExporterEnabled`, `Endpoint`, `ExporterProtocol`, `ExportTraces`/`ExportMetrics`/`ExportLogs`, `BatchDelayMilliseconds`, `ExportTimeoutMilliseconds`, `QueueCapacity`, `MaximumExportBatchSize`, `LogRateLimitBurst`, `ShutdownFlushTimeoutMilliseconds`, `Mcp:StdioSafeLogging`. Remote export is off by default. |
| ASP.NET intelligence | `TargetAppOptions` / `SqlOptions` / `RequestAuthOptions` / `McpServerOptions` | Per-consumer target/sql/request-auth config; see [consumer-connection-guide.md](../consumer-connection-guide.md). |

## Local commands

**Per-module stdio hosts** (`src/Hosts/`):

```powershell
# Session tools only
dotnet run --project src/Hosts/AgentSession.MCP.SessionHost/AgentSession.MCP.SessionHost.csproj
# AgentMemory tools only
dotnet run --project src/Hosts/AgentSession.MCP.MemoryHost/AgentSession.MCP.MemoryHost.csproj
# ASP.NET intelligence (api-db) tools only
dotnet run --project src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AgentSession.MCP.AspNetIntelligenceHost.csproj
```

## Storage assumptions

- Canonical state is repository-scoped filesystem records under `SystemStorage__Root`: sessions under `sessions/<repository-id>/...`, learning under `repositories/<repository-id>/AiLearning`, derived vectors under `.vector/qdrant`.
- The canonical record formats are frozen; there is no SQL/Redis/queue/task-store, and startup does not migrate or rewrite historical data.
- Qdrant/Ollama data is derived and rebuildable from canonical files; the lexical path keeps session and memory tools available during dependency outages.
- Multiple processes may share one root only when they intentionally share the same `Repository__Id`; the lock/coordinate path serializes mutations per repository.

## Future-module guidance

To add a module without breaking the architecture gates:

1. Create `<Name>.Contracts` (→ `Core`) and `<Name>` (→ `Core` + its contracts) under `src/Modules/`.
2. Add both projects to `AgentMcpHelper.slnx`.
3. Register services in one `Add<Name>Module` extension; bind/validate options with `ValidateOnStart`.
4. Add a dedicated stdio host `src/Hosts/AgentSession.MCP.<Name>Host` exposing its own `<Name>Tools` surface (per-group partials as needed), calling `mcp.WithTools<<Name>Tools>()` then `mcp.AddProtocolCore(expectedToolNames)`.
5. Update `ArchitecturePolicy` (project set, assembly set, package set, `ExpectedSolutionProjects`) and the contract/matrix baseline when the module set changes.
