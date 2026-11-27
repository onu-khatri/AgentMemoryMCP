# AgentMcpHelper

A .NET 10 stdio MCP server for restart-safe agent sessions, multi-agent coordination, tiered filesystem memory, local Ollama embeddings, repository-isolated Qdrant recall, and ASP.NET Core API/database intelligence.

## Build and run

```powershell
dotnet restore AgentMcpHelper.slnx
dotnet build AgentMcpHelper.slnx -c Release --no-restore
$env:Repository__Id = 'agent-memory-mcp'
# Session tools only
dotnet run --project src/Hosts/AgentSession.MCP.SessionHost/AgentSession.MCP.SessionHost.csproj -c Release --no-build
# AgentMemory tools only
dotnet run --project src/Hosts/AgentSession.MCP.MemoryHost/AgentSession.MCP.MemoryHost.csproj -c Release --no-build
# ASP.NET intelligence (api-db) tools only
dotnet run --project src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AgentSession.MCP.AspNetIntelligenceHost.csproj -c Release --no-build
```

The repository is a modular .NET 10 solution. See the [project map and dependency matrix](docs/architecture/project-map.md) for the full project layout, the allowed reference matrix, the module ownership template, configuration reference, and stdio run commands. Each module ships its own stdio host under `src/Hosts/`: `AgentSession.MCP.SessionHost`, `AgentSession.MCP.MemoryHost`, and `AgentSession.MCP.AspNetIntelligenceHost` (plus the shared `AgentSession.MCP.Hosting` bootstrap library). A client launches only the host(s) whose tools it needs; the tools live in their host, not in a shared surface.

`Repository__Id` is required and must be a stable lowercase ID containing letters, digits and single hyphens. Moving a checkout should preserve its ID. Different repositories need different IDs; worktrees share sessions and learning only when they intentionally share an ID.

## Install published hosts with npx

The `installer/` package publishes all hosts as Windows x64 framework-dependent binaries
(`.exe` + DLLs) and packs them into a shareable `onu-mcp-hosts` tarball. The installer asks
which hosts to install and copies only the selected ones into `%USERPROFILE%\.onu\<host>`.
It also writes `README.md`, `MCP-CLIENT-CONFIG.md`, and per-host help into that folder.

```powershell
pwsh ./installer/scripts/build-package.ps1
npx --yes ./installer/dist/onu-mcp-hosts-<version>.tgz
```

Quick local install into the real `%USERPROFILE%\.onu` plus a Session-host smoke test:

```powershell
pwsh ./installer/scripts/test-local.ps1
```

The target machine needs the .NET 10 ASP.NET Core Runtime (x64):
`Microsoft.NETCore.App 10.x` and `Microsoft.AspNetCore.App 10.x`. The installer does not
edit MCP client configuration; see `%USERPROFILE%\.onu\MCP-CLIENT-CONFIG.md` for examples.

Runtime storage defaults to `%USERPROFILE%/.codex/AgentMemory` and can be changed with the absolute local `SystemStorage__Root` setting. Sessions use `sessions/<repository-id>/<session-id>/coordination`; canonical learning uses `repositories/<repository-id>/AiLearning`; Qdrant data uses `.vector/qdrant`. The checkout's [AiLearning](AiLearning/README.md) directory contains documentation and schemas only.

## Tools

Each host exposes only its own module's tools:

- **SessionHost** — `create_or_activate_session`, `list_agent_sessions`, `append_agent_memory`, `coordinate_agent_task`, `resume_agent_session`, `checkpoint_agent_session`. Operates without Ollama or Qdrant.
- **MemoryHost** — the 20 `memory_*` tools for status, temp/short/long-candidate creation, get/update/recall, review, prepare/commit compaction, verified archives, explicit deletion, observation events, outcomes, promotion, supersession, retirement, cleanup, and repository-scoped reindexing. Semantic recall uses local `embeddinggemma` through Ollama and an isolated Qdrant collection, with lexical degraded behavior during dependency outages.
- **AspNetIntelligenceHost** — the 44 ASP.NET intelligence tools (Swagger/API discovery, EF/snapshot, migrations/drift, dependency tracing, and API testing/data) split into `Api`/`Schema`/`Service`/`Testing` partial surfaces. See [docs/consumer-connection-guide.md](docs/consumer-connection-guide.md).

Agents should treat the server as their primary persisted memory source: activate and fully resume the shared session before repeating work, use focused `memory_recall` queries for reusable learning, write session progress with `append_agent_memory`, and write cross-session learning with `memory_remember`. `coordinate_agent_task` alone changes task ownership/state, and `checkpoint_agent_session` only acknowledges a fully consumed snapshot. This keeps prompt context bounded while preserving restart and multi-agent continuity. Current code, tests, repository instructions and explicit user decisions remain authoritative over recalled advice.

See the [developer onboarding wiki](wiki/Dev/README.md), [agent and skill wiki](wiki/agent-ai-guidence/README.md), [MCP contract](AiLearning/MCP-CONTRACT.md), [parent/sub-agent example](AiLearning/PARENT-SUBAGENT-EXAMPLE.md), and [operations guide](AiLearning/OPERATIONS.md).

## Logging and OpenTelemetry

The server writes bounded structured JSON logs to stderr and keeps stdout protocol-only. Remote OTLP export is off by default. Start the disposable loopback collector with `./scripts/Start-AgentMemoryObservability.ps1 -Mode Local`, inspect health/queue/drop evidence with `./scripts/Check-AgentMemoryObservability.ps1 -Mode Local`, and stop it with `./scripts/Stop-AgentMemoryObservability.ps1 -Mode Local`. The local sink is tmpfs and is removed with the container.

The server consumes `OnuObservability.Hosting` and `OnuObservability.Mcp` `0.1.0-alpha.10`; reusable observability implementation and reference documentation are owned by the sibling [OnuObservability repository](../OnuObservability/README.md). AgentMemory-specific compatibility settings, application descriptors, dashboards/SLOs, runbooks, rollback, and verification commands are in the [service observability guide](docs/observability/README.md). Disabling remote export with `Observability__ExporterEnabled=false` preserves MCP behavior, local instrumentation, and safe stderr diagnostics.

## Local semantic services

The provided scripts do not install dependencies:

```powershell
$root = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.codex/AgentMemory'
ollama pull embeddinggemma
./scripts/Start-AgentMemoryQdrant.ps1 -SystemRoot $root
./scripts/Test-AgentMemoryDependencies.ps1 -SystemRoot $root
```

Qdrant binds to loopback and persists in the central root. Configuration, backup/restore, model migration/rollback, archive recovery and repository-scoped reset procedures are in the operations guide.

## Contract and trust boundaries

Each MCP tool uses typed camelCase JSON and snake_case enum values. Mutation operation IDs are replay-safe; revision conflicts require reread and explicit reconciliation. Protected removal and high-risk validation require external operator-managed grants scoped to repository, record revision and action. MCP tools cannot create those grants.

Memory is advisory. Current code, tests, repository instructions, approved plans and explicit user decisions remain authoritative. Store concise facts, evidence and rationale, never credentials or private chain-of-thought. Actor IDs are local provenance rather than authentication, and task claims cannot control side effects performed outside this server.

Legacy freeform append and generic artifact/final-plan tools were removed because they could not express the required structured coordination rules. Startup does not copy, rewrite or delete historical data. See [legacy reuse and rollback](AiLearning/LEGACY-REUSE.md).

The OpenSpec task list and acceptance report distinguish implemented, automated, live-integration and cross-platform evidence. Passing only unit tests does not establish production readiness.
