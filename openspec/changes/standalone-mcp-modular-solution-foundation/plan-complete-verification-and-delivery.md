---
kind: implementation-plan
status: Approved
scope: batch
change: standalone-mcp-modular-solution-foundation
tasks: 9.5,9.6,10.1,10.2,10.3,10.4,10.5
created_at: 2026-10-17
plan_version: 1
approved_at: 2026-10-17
approved_by: orchestration-driver
---

# Complete verification and delivery (tasks 9.5, 9.6, 10.1–10.5)

## Goal

- Restore a green `dotnet build AgentMemoryMCP.slnx -c Release` (today: 10 benchmark compile errors) and a green ArchitectureTests run (today: 6 failures on the StdioHost RID output path).
- Repair the half-migrated stdio process plumbing so the MCP contract/observability suites drive the real `AgentSession.MCP.StdioHost.dll`, and delete the legacy monolith/benchmark/worker/test roots.
- Populate the empty `EndToEndTests` project with independent-process HTTP coverage; add `deploy/` assets; rewrite CI; update docs; and execute the security + full verification matrix with per-result pass/fail/skipped/unverified recording.
- **Hard constraints (rules R4/R5/R6/R7):** no tool/resource/prompt/schema change (26-tool manifest frozen in `tests/AgentSession.MCP.ContractTests/CapabilityContractBaselineTests.cs:18-24`); no storage/record-format change; no new SQL/Redis/queue/task-store; preserve StdioHost package contract (PackageId `AgentSession.MCP`, PackAsTool, McpServer, self-contained single-file publish); central package management (identities in csproj, versions only in `Directory.Packages.props`); do not touch the staged `.gitignore` change, the staged `Requirements/standalone-mcp-server-architecture-requirements-dotnet10.md` deletion, or the untracked `Requirements/agent-memory-mcp-enhancement-gaps.BR.md` (R11).

## Changes

### `src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj` — Modify
**Why (R6):** `<SelfContained>true</SelfContained>` + `<RuntimeIdentifiers>` (line 4,7) make `dotnet build` emit `bin/Release/net10.0/<rid>/AgentSession.MCP.StdioHost.dll`, but `RepositoryGraph.Load` (`tests/AgentSession.MCP.ArchitectureTests/RepositoryGraph.cs:76-81`) requires the framework-dependent `bin/Release/net10.0/AgentSession.MCP.StdioHost.dll`. Self-contained must be publish-time only (CI already runs `dotnet publish -r <rid> --self-contained true`).
**Contract impact:** build output path changes to plain `bin/{config}/net10.0/`; publish/package self-contained single-file output is unchanged.
**Done when:** `dotnet build -c Release` produces `bin/Release/net10.0/AgentSession.MCP.StdioHost.dll` (no RID subfolder); `dotnet publish -r win-x64 --self-contained true` and `dotnet pack` still yield self-contained per-RID binaries (verified by re-running the baseline `stdio-publish`/`stdio-package`/`package-metadata-inspection` checks).

```diff
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <RuntimeIdentifiers>win-x64;win-arm64;osx-arm64;linux-x64;linux-arm64;linux-musl-x64</RuntimeIdentifiers>
    <PackAsTool>true</PackAsTool>
    <PackageType>McpServer</PackageType>
-   <SelfContained>true</SelfContained>
-   <PublishSelfContained>true</PublishSelfContained>
    <PublishSingleFile>true</PublishSingleFile>
```

### `benchmarks/AgentSession.MCP.Benchmarks/AgentSession.MCP.Benchmarks.csproj` — Modify
**Why (R10):** remove the deleted `..\..\AgentSession.MCP\AgentSession.MCP.csproj` reference and target only the assemblies the benchmark measures (Core for `IDependencyOperationTracker`/`DependencyOperation`; Infrastructure for `AddAgentSessionInfrastructure`/`AddAgentSessionInfrastructureTelemetry`).
**Contract impact:** no monolithic compatibility assembly is referenced.
**Done when:** benchmark compiles; ArchitectureTests report no `PROJECT_EDGE`/`PACKAGE_OWNER`/`ASSEMBLY_EDGE` for the Benchmark role.

```diff
  <ItemGroup>
-   <ProjectReference Include="..\..\AgentSession.MCP\AgentSession.MCP.csproj" />
    <ProjectReference Include="..\..\src\AgentSession.MCP.Core\AgentSession.MCP.Core.csproj" />
+   <ProjectReference Include="..\..\src\AgentSession.MCP.Infrastructure\AgentSession.MCP.Infrastructure.csproj" />
  </ItemGroup>
+ <ItemGroup>
+   <PackageReference Include="Microsoft.Extensions.Configuration" />
+   <PackageReference Include="Microsoft.Extensions.DependencyInjection" />
+   <PackageReference Include="Microsoft.Extensions.Logging" />
+   <PackageReference Include="ModelContextProtocol" />
+   <PackageReference Include="OnuObservability.Hosting" />
+   <PackageReference Include="OnuObservability.Mcp" />
+ </ItemGroup>
```

### `benchmarks/AgentSession.MCP.Benchmarks/Program.cs` — Modify
**Why (R10):** replace obsolete namespaces (`AgentSession.MCP.Extensions`, `AgentSession.MCP.Observability`, `AgentSession.MCP.Tools`, `AgentSession.MCP.Services`, `AgentSession.MCP.Helpers`) and the deleted `OnuObservabilityCompatibility.Create` shim with the current composition; migrate config keys `Observability:*` → `OnuObservability:*` (matches `src/AgentSession.MCP.Host/Program.cs:30-38` and `src/AgentSession.MCP.StdioHost/Program.cs:25-35`).
**Contract impact:** benchmark measures the same `IDependencyOperationTracker.TrackAsync` overhead; result JSON schema is unchanged.
**Done when:** `dotnet run --project benchmarks/... -c Release -- 250 out.json` exits 0 and writes the `BenchmarkResult` report.

```diff
- using AgentSession.MCP.Extensions;
- using AgentSession.MCP.Core.Observability;
- using AgentSession.MCP.Helpers;
- using AgentSession.MCP.Observability;
- using AgentSession.MCP.Services;
- using AgentSession.MCP.Tools;
+ using AgentSession.MCP.Core.Observability;
+ using AgentSession.MCP.Infrastructure.DependencyInjection;
+ using AgentSession.MCP.Infrastructure.Observability;
  using Microsoft.Extensions.Configuration;
  using Microsoft.Extensions.DependencyInjection;
+ using Microsoft.Extensions.Logging;
+ using ModelContextProtocol;
  using OnuObservability.Hosting.Composition;
  using OnuObservability.Mcp;
  using OpenTelemetry.Metrics;
  using OpenTelemetry.Trace;
```

```diff
-     var values = new Dictionary<string, string?>
-     {
-         ["Observability:ExporterEnabled"] = scenario.Export ? "true" : "false",
-         ["Observability:ExporterProtocol"] = "http/protobuf",
-         ["Observability:Endpoint"] = scenario.Backend is null ? null : $"http://127.0.0.1:{scenario.Backend.Port}",
-         ["Observability:ExportTraces"] = "true",
-         ["Observability:ExportMetrics"] = "true",
-         ["Observability:ExportLogs"] = scenario.Export ? "true" : "false",
-         ["Observability:BatchDelayMilliseconds"] = "60000",
-         ["Observability:ExportTimeoutMilliseconds"] = "1000",
-         ["Observability:QueueCapacity"] = "2048",
-         ["Observability:MaxExportBatchSize"] = "512",
-         ["Observability:LogRateLimitBurst"] = "10000",
-         ["Repository:Id"] = "benchmark",
-     };
+     var values = new Dictionary<string, string?>
+     {
+         ["OnuObservability:ServiceName"] = "agent-memory-benchmark",
+         ["OnuObservability:ExporterEnabled"] = scenario.Export ? "true" : "false",
+         ["OnuObservability:ExporterProtocol"] = "http/protobuf",
+         ["OnuObservability:Endpoint"] = scenario.Backend is null ? null : $"http://127.0.0.1:{scenario.Backend.Port}",
+         ["OnuObservability:ExportTraces"] = "true",
+         ["OnuObservability:ExportMetrics"] = "true",
+         ["OnuObservability:ExportLogs"] = scenario.Export ? "true" : "false",
+         ["OnuObservability:BatchDelayMilliseconds"] = "60000",
+         ["OnuObservability:ExportTimeoutMilliseconds"] = "1000",
+         ["OnuObservability:QueueCapacity"] = "2048",
+         ["OnuObservability:MaxExportBatchSize"] = "512",
+         ["OnuObservability:LogRateLimitBurst"] = "10000",
+         ["Repository:Id"] = "benchmark",
+     };
  var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
  var collection = new ServiceCollection();
  collection.AddLogging();
  var observability = collection
-     .AddOnuObservability(OnuObservabilityCompatibility.Create(configuration))
-     .AddAgentMemoryTelemetry();
- collection.AddMemoryStorageConfiguration(configuration);
+     .AddOnuObservability(configuration)
+     .AddAgentSessionInfrastructureTelemetry()
+     .AddOutboundHttpClientInstrumentation(static request =>
+         request.RequestUri is { IsLoopback: true } uri
+         && uri.AbsolutePath is "/api/tags" or "/api/embed");
+ collection.AddAgentSessionInfrastructure(configuration);
  collection.AddMcpServer().WithOnuObservability(observability);
```

### `Directory.Packages.props` — Modify
**Why (R7):** the benchmark now references `Microsoft.Extensions.Logging` (for `AddLogging`); central package management requires its version here.
**Contract impact:** new managed package version only.
**Done when:** deterministic `dotnet restore AgentMemoryMCP.slnx --locked-mode`/`--force-evaluate` succeeds.

```diff
  <PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.12" />
+ <PackageVersion Include="Microsoft.Extensions.Logging" Version="10.0.12" />
```

### `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs` — Modify
**Why (R10/R2):** the Benchmark role currently allows the monolithic `AgentSession.MCP` (`:220,279,306-308`) and has no package governance, which would either reject the fixed benchmark or still permit reintroducing the monolith. Remove the dead transitional `LegacyExecutable`/`LegacyTests` roles (`LegacyProject`, `LegacyCompatibilityAssemblies`, `LegacyCompatibilityProjects`, `LegacyTestAssemblies`, `LegacyTestProjects`, and their `Classify`/switch arms) now that `AgentSession.MCP/` and `AgentSession.MCP.Tests/` are deleted.
**Contract impact:** architecture policy matches the final graph; no monolithic-compatibility allowance remains.
**Done when:** `ArchitectureTests` 28/28 pass against the real build.

```diff
- ProjectRole.Benchmark => Set("AgentSession.MCP", "AgentSession.MCP.Core"),   // EvaluateProjectEdge
+ ProjectRole.Benchmark => Set("AgentSession.MCP.Core", "AgentSession.MCP.Infrastructure"),
```
Add a package set and a `EvaluatePackageReferences` arm:
```diff
+ private static readonly IReadOnlySet<string> BenchmarkPackages = Set(
+     "Microsoft.Extensions.Configuration", "Microsoft.Extensions.DependencyInjection",
+     "Microsoft.Extensions.Logging", "ModelContextProtocol", "OnuObservability.Hosting", "OnuObservability.Mcp");
```
```diff
+ ProjectRole.Benchmark => BenchmarkPackages,
```
Update the exact-project set (`EvaluateExactProjectSet`, `:306-308`):
```diff
- ProjectRole.Benchmark => Set(LegacyProject, "src/AgentSession.MCP.Core/AgentSession.MCP.Core.csproj"),
+ ProjectRole.Benchmark => Set(
+     "src/AgentSession.MCP.Core/AgentSession.MCP.Core.csproj",
+     "src/AgentSession.MCP.Infrastructure/AgentSession.MCP.Infrastructure.csproj"),
```
Mirror the assembly-edge arm (`EvaluateAssemblyEdge`, `:279`) to `Set("AgentSession.MCP.Core", "AgentSession.MCP.Infrastructure")`.

### `AgentSession.MCP.Tests/McpProcess.cs` → `tests/AgentSession.MCP.IntegrationTests/McpProcess.cs` — Move + Modify
**Why:** this is the stdio client driver; it must drive the real `AgentSession.MCP.StdioHost.dll`, not the deleted `AgentSession.MCP.dll`. Physical move removes the `<Compile Include>` cross-folder link smell.
**Contract impact:** no behavioral change to MCP protocol assertions; only the launch binary name changes.
**Done when:** MCP round-trip tests launch and pass against the new StdioHost.

```diff
  var folder = Path.Combine(AppContext.BaseDirectory, "worker");
  var start = new ProcessStartInfo("dotnet") { ... };
- foreach (var argument in new[] { "exec", "--runtimeconfig", Path.Combine(folder, "AgentSession.MCP.runtimeconfig.json"),
-     "--depsfile", Path.Combine(folder, "AgentSession.MCP.deps.json"), Path.Combine(folder, "AgentSession.MCP.dll") })
+ foreach (var argument in new[] { "exec", "--runtimeconfig", Path.Combine(folder, "AgentSession.MCP.StdioHost.runtimeconfig.json"),
+     "--depsfile", Path.Combine(folder, "AgentSession.MCP.StdioHost.deps.json"), Path.Combine(folder, "AgentSession.MCP.StdioHost.dll") })
      start.ArgumentList.Add(argument);
```
Also update the namespace `AgentSession.MCP.Tests` → `AgentSession.MCP.IntegrationTests`.

### `AgentSession.MCP.Tests/WorkerProcess.cs` → `tests/AgentSession.MCP.IntegrationTests/WorkerProcess.cs` — Move
**Why:** test-support driver for the lock/coordinate worker; already targets the correct `worker/AgentSession.MCP.TestWorker.dll` (`:12`).
**Contract impact:** none.
**Done when:** compiles under `AgentSession.MCP.IntegrationTests` and lock/coordinate scenarios pass.

### `tests/AgentSession.MCP.IntegrationTests/AgentSession.MCP.IntegrationTests.csproj` — Modify
**Why:** replace the legacy `McpProcess.cs` link and the rename hack with a target that stages BOTH the TestWorker and the framework-dependent StdioHost into `$(OutDir)worker/`.
**Contract impact:** no project reference to StdioHost is added (preserves the integration-test reference matrix `ArchitecturePolicy.cs:100-106`); StdioHost is built as an external MSBuild step only.
**Done when:** `worker/` contains `AgentSession.MCP.TestWorker.dll` and `AgentSession.MCP.StdioHost.dll` (+ deps/runtimeconfig) after build.

```diff
-   <Compile Include="../../AgentSession.MCP.Tests/McpProcess.cs" Link="McpProcess.cs" />
```
```diff
- <Target Name="CopyTestWorker" AfterTargets="Build">
+ <Target Name="CopyWorkerAndStdioHost" AfterTargets="Build">
    <MSBuild Projects="../AgentSession.MCP.TestWorker/AgentSession.MCP.TestWorker.csproj"
             Targets="Build"
             Properties="Configuration=$(Configuration)" />
+   <MSBuild Projects="../../src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj"
+            Targets="Build"
+            Properties="Configuration=$(Configuration)" />
    <ItemGroup>
      <WorkerFiles Include="../AgentSession.MCP.TestWorker/bin/$(Configuration)/net10.0/**/*" />
+     <StdioHostFiles Include="../../src/AgentSession.MCP.StdioHost/bin/$(Configuration)/net10.0/**/*" />
    </ItemGroup>
    <Copy SourceFiles="@(WorkerFiles)" DestinationFiles="@(WorkerFiles->'$(OutDir)worker/%(RecursiveDir)%(Filename)%(Extension)')" />
-   <Copy SourceFiles="../AgentSession.MCP.TestWorker/bin/$(Configuration)/net10.0/AgentSession.MCP.TestWorker.runtimeconfig.json"
-         DestinationFiles="$(OutDir)worker/AgentSession.MCP.runtimeconfig.json" />
+   <Copy SourceFiles="@(StdioHostFiles)" DestinationFiles="@(StdioHostFiles->'$(OutDir)worker/%(RecursiveDir)%(Filename)%(Extension)')" />
  </Target>
```

### `AgentSession.MCP.Tests/{McpSessionTests,ObservabilityConsumerParityTests,AgentMemoryTelemetrySchemaTests,CollectorIntegrationTests}.cs` → `tests/AgentSession.MCP.IntegrationTests/` — Move + Modify
**Why (R4/R8/R10):** preserve the real stdio round-trip, telemetry-schema, consumer-parity, and env-gated collector suites; migrate namespace `AgentSession.MCP.Tests` → `AgentSession.MCP.IntegrationTests`. In `ObservabilityConsumerParityTests` and `CollectorIntegrationTests`, update observability env-var keys `Observability__*` → `OnuObservability__*` (the StdioHost reads `OnuObservability:*` per `src/AgentSession.MCP.StdioHost/Program.cs:29-35`); keep `OTEL_*` standard vars unchanged.
**Contract impact:** the 26-tool discovery/schema/description assertions in `McpSessionTests` remain intact (no tool change).
**Done when:** `dotnet test tests/AgentSession.MCP.IntegrationTests/... -c Release --no-build` passes the deterministic tests; `CollectorIntegrationTests` reports `Skipped` unless `AGENT_MEMORY_RUN_COLLECTOR_TESTS`/`AGENT_MEMORY_RUN_COLLECTOR_FAILURE_TESTS` are set.

### `AgentSession.MCP.Tests/ThreadSafeCollection.cs` — Delete (legacy duplicate)
**Why:** `tests/AgentSession.MCP.IntegrationTests/ThreadSafeCollection.cs` is already the migrated copy.
**Contract impact:** none.
**Done when:** legacy folder contains no source files.

### Legacy root folders `AgentSession.MCP/`, `AgentSession.MCP.Benchmarks/`, `AgentSession.MCP.TestWorker/`, `AgentSession.MCP.Tests/` — Delete
**Why (R10):** remove the monolithic remnants and their orphaned csproj/bin/obj/TestResults; nothing in `.slnx` references them (`AgentMemoryMCP.slnx` lists only `src/`, `tests/`, `benchmarks/`).
**Contract impact:** none (the `invalid-legacy-entry` ArchitectureTests fixture continues to reject re-adding `AgentSession.MCP/AgentSession.MCP.csproj`).
**Done when:** `ArchitectureGraphTests.Real_role_specific_project_references_are_exactly_bounded` (`:125`) still asserts the legacy csproj is absent; `git status` shows only intended deletions.

### `scripts/Test-AgentMemoryObservabilityAssetOwnership.ps1` — Modify
**Why (R6):** line 60 reads the deleted `AgentSession.MCP/AgentSession.MCP.csproj` to verify OnuObservability consumption; the consumer is now `AgentSession.MCP.StdioHost`.
**Contract impact:** CI "Validate observability asset ownership" keeps working.
**Done when:** script exits 0.

```diff
- [xml]$consumerProject = Get-Content -LiteralPath (Join-Path $repositoryRoot 'AgentSession.MCP/AgentSession.MCP.csproj')
+ [xml]$consumerProject = Get-Content -LiteralPath (Join-Path $repositoryRoot 'src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj')
```

### `scripts/Measure-AgentMemoryObservability.ps1` — Modify
**Why:** line 10 points to the deleted `AgentSession.MCP.Benchmarks/...csproj`.
**Contract impact:** benchmark driver works.
**Done when:** `$project = Join-Path $repository 'benchmarks/AgentSession.MCP.Benchmarks/AgentSession.MCP.Benchmarks.csproj'`.

### `tests/AgentSession.MCP.EndToEndTests/*` (new files) + csproj — Populate
**Why (task 9.5, R9):** the project is an empty xunit scaffold. Add independent-process HTTP-host coverage mirroring `scripts/Test-StandaloneMcpHost.ps1`, using the existing 26-tool baseline and no new tool.
**Contract impact:** none to production; E2E spawns the HTTP host as a child process.
**Done when:** each scenario below passes deterministically (no Docker/Ollama/Qdrant required) or is explicitly recorded `unverified`/`skipped` with evidence — never a false success.

Coverage scenarios (one xunit fact each, gated by a shared `HttpHostProcess` fixture that builds `src/AgentSession.MCP.Host` and launches `dotnet run --project ... --urls http://127.0.0.1:<port>`):
- **Health/readiness:** `/health/live` 200 and `/health/ready` 200 with `{"status":"..."}`, redacted (no storage root/token/exceptions) — `ServiceDefaultsExtensions.cs:39-47`.
- **Authorized existing-tool flow:** `Bearer <token>` `tools/list` returns the 26 tools; `memory_status`/`create_or_activate_session` succeed; 401 for missing/malformed/duplicate/invalid bearer; 429 after pre-auth exhaustion; 403 `repository_mismatch` on `X-Repository-Id` mismatch (mirrors `Test-StandaloneMcpHost.ps1:142-171`).
- **Restart continuity:** create a session/memory against a fixed `SystemStorage__Root`, stop the host, relaunch, `resume_agent_session`/`memory_get` returns persisted state (canonical storage survives restart; R5).
- **Graceful shutdown:** close stdin/SIGINT and assert exit within `Host__ShutdownTimeoutSeconds` without forced termination.
- **Telemetry export:** with `OnuObservability__ExporterEnabled=true` + `OnuObservability__Endpoint` to a loopback collector, assert `mcp.tool.completed` diagnostic and bounded stderr; when no collector is available, record the scenario `Skipped`/`unverified` (do not assert success).
- **Shared-storage replica behavior:** launch two hosts on different ports against the same `SystemStorage__Root`/`Repository__Id`; write from one, read from the other (authoritative durable state, no sticky session). Scope the claim to what is actually verified (single-host filesystem) — no universal distributed-filesystem guarantee (design.md "Risks").

### `deploy/Dockerfile` — Add
**Why (task 10.1, R9):** multi-stage build of `AgentSession.MCP.Host` (ASP.NET Core).
**Contract impact:** none.
**Done when:** `docker build` produces an image and `docker run` starts the host with `/health/live` 200 (or, if Docker is unavailable in this environment, the result is recorded `unverified` with the exact command attempted — never a fake success).

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/AgentSession.MCP.Host/AgentSession.MCP.Host.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "AgentSession.MCP.Host.dll"]
```

### `deploy/compose.yaml` + `deploy/environments/*.env.example` + `.dockerignore` — Add
**Why (task 10.1, R6/R8):** host service + canonical storage mount + optional observability collector; non-secret local auth defaults; health/readiness probes; protocol-safe logging.
**Contract impact:** none.
**Done when:** `docker compose config --quiet` validates; the env example contains only non-secret placeholders (e.g., `HOST__AUTHENTICATION__TOKEN=replace-with-32-plus-char-local-token`, `HOST__AUTHENTICATION__CLIENTID=local`, scope list, `REPOSITORY__ID=`, `SYSTEMSTORAGE__ROOT=/data`, ports), and `HEALTHCHECK`/compose `healthcheck` hits `/health/live`; `docker compose up` maps `/data` as the canonical mount and sets `OnuObservability__Mcp__StdioSafeLogging`/redaction-safe logging. Docker-unavailable ⇒ record `unverified`.

### `.github/workflows/ci.yml` — Rewrite
**Why (task 10.2, R9):** replace legacy paths and add missing jobs/steps.
**Contract impact:** CI only.
**Done when:** `verify` job runs (in order) `dotnet restore AgentMemoryMCP.slnx --force-evaluate`, `./scripts/Test-AgentMemoryObservabilityAssetOwnership.ps1`, `dotnet format AgentMemoryMCP.slnx --verify-no-changes`, `dotnet build -c Release --no-restore`, then `dotnet test` for UnitTests, ArchitectureTests, IntegrationTests, ContractTests, and applicable EndToEndTests; publish `src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj -r ${{ matrix.rid }} --self-contained true`; run `Test-PublishedMcp.ps1`; run `dotnet list package --vulnerable --include-transitive`; container build (`docker build -f deploy/Dockerfile`); and seed-failure smoke (a temporary architecture/contract regression fixture is rejected). `observability-collector` and `semantic-integration` jobs point `--filter` at `tests/AgentSession.MCP.IntegrationTests/...` (`CollectorIntegrationTests`, `Category=QdrantIntegration|Category=SemanticIntegration`) with the Docker-unavailable ⇒ `unverified` pattern retained.

### `README.md`, `wiki/Dev/*`, `AiLearning/OPERATIONS.md`, `AiLearning/MCP-CONTRACT.md`, `docs/observability/verification.md` — Modify/Add
**Why (task 10.3):** replace monolith-centric paths with the final project map, the allowed dependency matrix (from `ArchitecturePolicy.AllowedProductionReferences`/design.md decision 2), module ownership template, registration flow, config reference (`HostOptions`/`RepositoryOptions`/`SystemStorageOptions`/`OnuObservability:*`), local HTTP (`scripts/Test-StandaloneMcpHost.ps1`) + stdio (`src/AgentSession.MCP.StdioHost/README.md`) commands, storage assumptions, and future-module guidance.
**Contract impact:** docs only.
**Done when:** every path/link/command resolves from the repo root (no `AgentSession.MCP/AgentSession.MCP.csproj` or `AgentSession.MCP.Tests/` references remain); `docs/observability/verification.md:31` no longer cites the deleted `AgentSession.MCP.Tests/TestResults/...trx` as an authoritative path (point to `openspec/.../evidence/baselines/` instead).

## Ordered steps

1. **Unblock the build + architecture (9.6).** Apply the StdioHost csproj, benchmark csproj/Program.cs, `Directory.Packages.props`, and `ArchitecturePolicy.cs` changes. *Done when:* `dotnet build AgentMemoryMCP.slnx -c Release` exits 0 and `dotnet test tests/AgentSession.MCP.ArchitectureTests -c Release --no-build` is 28/28.
2. **Repair stdio plumbing (9.6).** Move `McpProcess.cs`/`WorkerProcess.cs` into IntegrationTests (namespace + binary-name fix) and rewrite the copy target to stage both TestWorker and StdioHost. *Done when:* `worker/` contains both binaries after build.
3. **Migrate the legacy test suites + delete legacy roots (9.6).** Move the four suites into IntegrationTests (namespace + `OnuObservability__*` keys), delete the four legacy root folders, fix `Test-AgentMemoryObservabilityAssetOwnership.ps1` and `Measure-AgentMemoryObservability.ps1`. *Done when:* `git status` shows only intended removals; `dotnet test tests/AgentSession.MCP.IntegrationTests` and `tests/AgentSession.MCP.ContractTests` pass (collector/Qdrant/Ollama tests skip).
4. **Populate EndToEndTests (9.5).** Add the process fixture and the six scenario groups. *Done when:* deterministic scenarios pass; Docker/provider scenarios are recorded `unverified`/`skipped` when absent.
5. **Add deployment assets (10.1).** Add `deploy/Dockerfile`, `deploy/compose.yaml`, `deploy/environments/*.env.example`, `.dockerignore`. *Done when:* `docker compose config --quiet` passes and `docker build` succeeds, or Docker-unavailable is recorded as `unverified`.
6. **Rewrite CI (10.2).** Replace legacy paths and add format/arch/contract/integration/E2E/scan/container steps; keep collector + semantic jobs on the new IntegrationTests path. *Done when:* `ci.yml` references no `AgentSession.MCP/` or `AgentSession.MCP.Tests/` path and lists every required job.
7. **Update docs (10.3).** Update root/module/deployment docs with project map, dependency matrix, ownership template, registration flow, config, local commands, storage assumptions, future-module guidance. *Done when:* no legacy paths remain and commands resolve from repo root.
8. **Security checks (10.4).** Run `dotnet list package --vulnerable --include-transitive`, secret/redaction checks (existing `Test-AgentMemoryObservabilityAssetOwnership.ps1`, `Test-StandaloneMcpHost.ps1` redaction assertions, `ObservabilityConsumerParityTests` canaries), and least-privilege auth tests (401/403/scope in EndToEndTests + `CapabilityContractBaselineTests.Capability_descriptors_use_the_approved_operation_scopes`). *Done when:* findings are resolved or explicitly recorded.
9. **Full clean matrix + baseline comparison (10.5).** Run the complete clean restore, format, Release build, all test projects, package build, container checks, and contract-baseline comparison; record each as passed/failed/skipped/unverified. *Done when:* every result is recorded separately and the 26-tool manifest + storage format show no delta.

## Validation

- `dotnet restore AgentMemoryMCP.slnx --force-evaluate` (deterministic restore; expect exit 0)
- `dotnet format AgentMemoryMCP.slnx --verify-no-changes` (expect exit 0)
- `dotnet build AgentMemoryMCP.slnx -c Release --no-restore` (expect exit 0; no benchmark errors, plain `StdioHost.dll` path)
- `dotnet test tests/AgentSession.MCP.ArchitectureTests -c Release --no-build` (expect 28/28)
- `dotnet test tests/AgentSession.MCP.UnitTests -c Release --no-build` (expect 41/0)
- `dotnet test tests/AgentSession.MCP.ContractTests -c Release --no-build` (expect 9/0 + migrated stdio suite passing)
- `dotnet test tests/AgentSession.MCP.IntegrationTests -c Release --no-build` (deterministic pass; collector/Qdrant/Ollama skips)
- `dotnet test tests/AgentSession.MCP.EndToEndTests -c Release --no-build` (deterministic pass; Docker/provider `unverified`)
- `dotnet pack src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj -c Release --no-restore -o <tmp>/pack` + inspect nupkg for per-RID self-contained binaries (confirm R6)
- `dotnet publish src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj -c Release -r win-x64 --self-contained true --no-restore -o <tmp>/publish` + `./scripts/Test-PublishedMcp.ps1 -Executable <tmp>/publish/AgentSession.MCP.StdioHost.exe ...` (26 unique tools; graceful shutdown)
- `./scripts/Test-StandaloneMcpHost.ps1 -Project src/AgentSession.MCP.Host/AgentSession.MCP.Host.csproj -RepositoryId <id> -Token <token>` (HTTP smoke)
- `docker build -f deploy/Dockerfile .` and `docker compose config --quiet` (or record `unverified`)
- `dotnet list package --vulnerable --include-transitive` (no unremediated criticals; findings recorded)

**Rollback/recovery:** steps 1–3 are independent of steps 4–9; commit after each step so a failing E2E/deploy/CI/doc change can be reverted without disturbing the green build. No data rollback or record transformation is involved (R5).

## Open decisions

None blocking — the tasks are explicit and the technical choices above follow the driver's stated preferences and repository evidence. Two confirmations for the reviewer's awareness (not gating):
- StdioHost self-contained is scoped to publish/pack via removing build-time `SelfContained`/`PublishSelfContained` (Step 1); `dotnet pack` must still emit per-RID self-contained binaries — verified in Validation (fallback if it regresses: re-add `<SelfContained Condition="'$(IsPacking)' == 'true'">true</SelfContained>`).
- The migrated stdio round-trip suites land in **IntegrationTests** (the process harness + worker/stdio staging already live there), while ContractTests retains the in-process reflection baseline (`CapabilityContractBaselineTests`). This preserves task 9.3's independent-client intent without duplicating the process plumbing.

## References

- `plan-complete-verification-and-delivery.pre-plan-evidence.md` — rule inventory (R1–R11), seed→question→hits reconnaissance log, rule-to-evidence rows, current-state notes, anti-anchoring notes. Read when validating a design decision during implementation.
- `plan-complete-verification-and-delivery.post-plan-evidence.md` — (to be created during implementation) command outputs and per-result pass/fail/skipped/unverified evidence for Validation.
- `plan-complete-verification-and-delivery.working-evidence.md` — (to be created during implementation) self-review narrative, rejected alternatives, deferred decisions, revision history.
