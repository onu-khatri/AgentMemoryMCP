# Pre-plan evidence — standalone-mcp-modular-solution-foundation (tasks 9.5, 9.6, 10.1–10.5)

Companion to `plan-complete-verification-and-delivery.md`. Read only when validating a design decision during implementation.

## 1. Rule inventory (authorities)

Normative rules extracted from `openspec/changes/standalone-mcp-modular-solution-foundation/design.md`, `specs/.../spec.md`, and `proposal.md`. No root `AGENTS.md` or `KnowledgeBase/INDEX.md` exists in this repo (glob returned none); the OpenSpec change is the authority.

- R1 (design decision 2 + spec "Enforced multi-project architecture"): allowed project-reference matrix is authoritative; any reference not listed is prohibited. Host/StdioHost are the only composition roots.
- R2 (design decision 5 + spec "Thin protocol boundary"): Protocol is the only MCP SDK adapter; references module contracts, never implementations.
- R3 (spec "Stable Core"): Core references nothing; no ASP.NET/MCP/provider SDKs.
- R4 (spec "Explicit composition" + proposal "Compatibility"): no add/remove/rename of MCP tools/resources/prompts; the 26-tool manifest is frozen (`tests/AgentSession.MCP.ContractTests/CapabilityContractBaselineTests.cs:18-24`).
- R5 (spec "Canonical state compatibility"): preserve repository-scoped canonical filesystem records; no SQL/Redis/queue/task-store/new-format.
- R6 (design decision 1): StdioHost retains PackageId `AgentSession.MCP`, PackAsTool, McpServer package type, self-contained single-file publish (`.mcp/server.json`, StdioHost csproj:11-13).
- R7 (design decision 8): central package management; csproj declares identities only; versions only in `Directory.Packages.props`.
- R8 (design decision 9): secrets/raw exceptions/unbounded dimensions must not leak; redaction and bounded dimensions are first-class.
- R9 (spec "Layered verification and delivery gates"): CI runs deterministic restore, format, Release build, unit/arch/integration/contract tests, security/dependency scan, container build, E2E.
- R10 (design decision 10): benchmark references only the assemblies it measures; TestWorker is test-support; no monolithic compatibility assembly.
- R11 (proposal "Impact" + driver constraint): do NOT touch staged `.gitignore` change, staged deletion of `Requirements/standalone-mcp-server-architecture-requirements-dotnet10.md`, or untracked `Requirements/agent-memory-mcp-enhancement-gaps.BR.md`.

## 2. Seed → question → hits log (code reconnaissance)

| Seed | Question | Hits (file:line) | Resolution |
|---|---|---|---|
| benchmark csproj ref | which project is broken? | `benchmarks/AgentSession.MCP.Benchmarks/AgentSession.MCP.Benchmarks.csproj:8` → `..\..\AgentSession.MCP\AgentSession.MCP.csproj` (deleted) | replace with Core + Infrastructure |
| benchmark `IDependencyOperationTracker` | where does it live now? | `src/AgentSession.MCP.Core/Observability/IDependencyOperationTracker.cs:1` (`AgentSession.MCP.Core.Observability`) | Core project ref |
| benchmark `DependencyOperation.Internal` | where? | `src/AgentSession.MCP.Core/Observability/DependencyOperation.cs:37` | Core project ref |
| benchmark `AddOnuObservability` | obsolete `OnuObservabilityCompatibility`? | `grep OnuObservabilityCompatibility` → only benchmark; Host uses `AddOnuObservability(configuration)` directly (`src/AgentSession.MCP.Host/Program.cs:39`) | use `AddOnuObservability(configuration)` |
| benchmark `AddAgentMemoryTelemetry` | production equivalent? | test shim `tests/AgentSession.MCP.IntegrationTests/TestAgentMemoryCompositionExtensions.cs:20-27` = `AddAgentSessionInfrastructureTelemetry().AddOutboundHttpClientInstrumentation(...)`; production `src/AgentSession.MCP.Infrastructure/Observability/InfrastructureObservabilityExtensions.cs:8` | inline both extensions |
| benchmark `AddMemoryStorageConfiguration` | production equivalent? | `src/AgentSession.MCP.Infrastructure/DependencyInjection/InfrastructureServiceCollectionExtensions.cs:17` `AddAgentSessionInfrastructure` registers `IDependencyOperationTracker` (line 57) | use `AddAgentSessionInfrastructure` |
| benchmark `AddMcpServer`/`WithOnuObservability` | source? | StdioHost `Program.cs:46` `.AddMcpServer()` (ModelContextProtocol) + `.WithOnuObservability` (OnuObservability.Mcp) | ModelContextProtocol + OnuObservability.Mcp packages |
| obsolete namespaces | still exist? | `namespace AgentSession.MCP.(Extensions|Observability|Tools)` → only test shim `Extensions`; none in src. `Services`/`Helpers`/`Contracts`/`Models`/`Options` still exist (retained) | `Extensions`/`Observability`/`Tools` obsolete |
| StdioHost RID path | why arch test fails? | `src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj:4,7-8` (`RuntimeIdentifiers`, `SelfContained=true`, `PublishSelfContained=true`); `tests/AgentSession.MCP.ArchitectureTests/RepositoryGraph.cs:76-81` expects `bin/{config}/net10.0/{AssemblyName}.dll` | remove build-time SelfContained |
| stdio plumbing | binary name mismatch | `AgentSession.MCP.Tests/McpProcess.cs:35-36` drives `worker/AgentSession.MCP.dll`; new host is `AgentSession.MCP.StdioHost.dll` (StdioHost csproj) | fix McpProcess + copy target |
| cross-project link | link smell | `tests/AgentSession.MCP.IntegrationTests/AgentSession.MCP.IntegrationTests.csproj:21` `<Compile Include="../../AgentSession.MCP.Tests/McpProcess.cs">`; `:29-39` CopyTestWorker renames runtimeconfig | move files physically, fix target |
| arch policy Benchmark role | still expects monolith | `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs:220,279,306-308` `Set("AgentSession.MCP","AgentSession.MCP.Core")`; no package governance for Benchmark | update role + add package set |
| asset-ownership script | legacy path | `scripts/Test-AgentMemoryObservabilityAssetOwnership.ps1:60` reads `AgentSession.MCP/AgentSession.MCP.csproj` | point to StdioHost csproj |
| measure script | legacy path | `scripts/Measure-AgentMemoryObservability.ps1:10` reads `AgentSession.MCP.Benchmarks/...csproj` | point to `benchmarks/...` |
| CI | legacy paths | `.github/workflows/ci.yml:50,52,54,65,130,148,189,194` | rewrite |
| docs legacy paths | README + wiki | `README.md:11`, `AiLearning/OPERATIONS.md:32`, `AiLearning/MCP-CONTRACT.md:39`, `wiki/Dev/*`, `docs/observability/verification.md:31` | update |
| deploy | exists? | `Test-Path deploy` → False; no `.dockerignore` | create 10.1 assets |

## 3. Rule-to-evidence verification rows

| Rule | Evidence (file:line) | Status |
|---|---|---|
| R4 26-tool manifest | `CapabilityContractBaselineTests.cs:18-24` ExpectedNames (26) | unchanged; reuse |
| R6 package contract | `StdioHost.csproj:4-14` + `.mcp/server.json` | preserve |
| R6 self-contained publish command | evidence `verification-results.json` stdio-publish `-r win-x64 --self-contained true` | preserve |
| R7 central packages | `Directory.Packages.props` (no `Microsoft.Extensions.Logging`, no `OpenTelemetry` core, has OnuObservability 0.1.0-alpha.10, ModelContextProtocol 2.2.0) | add `Microsoft.Extensions.Logging` 10.0.12 for benchmark |
| R10 benchmark measures tracker only | benchmark `Program.cs:111-126` uses `IDependencyOperationTracker.TrackAsync` | benchmark needs Core+Infrastructure only |
| Health/readiness surface | `ServiceDefaultsExtensions.cs:39-47` `/health/live`+`/health/ready`; `Host/Program.cs:49` `HostReadinessCheck` tag "ready" | reuse in E2E + deploy probes |
| Local bearer auth | `LocalBearerAuthentication.cs`; `HostOptions.cs:16-43` (Token ≥32, ClientId, Scopes) | reuse in deploy env example |
| Canonical storage env | `Host/Program.cs` uses `Host__*`, `Repository__Id`, `SystemStorage__Root` | deploy env example |
| Stdio config keys | `StdioHost/Program.cs:29-35` `OnuObservability:*` | migrated tests must use `OnuObservability__*`, not `Observability__*` |

## 4. Current-state notes

- Build broken only in benchmarks (10 errors); UnitTests 41/0, ContractTests 9/0, ArchitectureTests 28 total/6 fail (StdioHost RID path).
- Legacy root dirs `AgentSession.MCP/` (empty), `AgentSession.MCP.Benchmarks/` (empty), `AgentSession.MCP.TestWorker/` (empty), `AgentSession.MCP.Tests/` (7 source files + bin/obj/TestResults) remain.
- `tests/AgentSession.MCP.IntegrationTests/` already holds `ThreadSafeCollection.cs`, `TestAgentMemoryCompositionExtensions.cs`, `TestDependencyFailureRecorder.cs` (duplicates of legacy helpers) + `CopyTestWorker` target + `McpProcess.cs` link.
- `McpSessionTests.cs` (1052 lines) is the real stdio round-trip contract suite; `ObservabilityConsumerParityTests.cs` + `CollectorIntegrationTests.cs` are env-gated observability suites; `AgentMemoryTelemetrySchemaTests.cs` asserts 17 `agentmemory.*` operations + no legacy `McpTelemetry`.

## 5. Anti-anchoring notes

- Do NOT anchor benchmark fix to the legacy `OnuObservabilityCompatibility.Create` shim (gone). Anchor to `Host/Program.cs` + `TestAgentMemoryCompositionExtensions.cs`.
- Do NOT anchor stdio plumbing to the rename hack (`AgentSession.MCP.TestWorker.runtimeconfig.json` → `AgentSession.MCP.runtimeconfig.json`); that conflated the MCP server binary with the lock/coordinate worker. The two binaries are distinct: `AgentSession.MCP.StdioHost.dll` (MCP server) and `AgentSession.MCP.TestWorker.dll` (lock/coordinate worker).
- Do NOT change storage semantics or add tools while migrating tests (R4/R5).
