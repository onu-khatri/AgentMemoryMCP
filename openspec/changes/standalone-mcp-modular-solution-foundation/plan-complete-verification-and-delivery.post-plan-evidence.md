# Post-plan evidence — standalone-mcp-modular-solution-foundation (tasks 9.5, 9.6, 10.1–10.5)

Companion to `plan-complete-verification-and-delivery.md`. Records command outputs and per-result pass/fail/skipped/unverified evidence during implementation.

---

## Slice 1 (Steps 1–3)

Implemented 2026-10-17 against the approved implementation plan. Scope: unblock build + architecture tests, repair stdio plumbing, migrate legacy test suites, delete legacy roots. Steps 4–9 (E2E, deploy, CI, docs, verification) were NOT started.

### Files changed

**Modified**
- `src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj` — removed build-time `<SelfContained>`/`<PublishSelfContained>` so `dotnet build -c Release` emits `bin/Release/net10.0/AgentSession.MCP.StdioHost.dll` (no RID subfolder).
- `benchmarks/AgentSession.MCP.Benchmarks/AgentSession.MCP.Benchmarks.csproj` — replaced deleted `..\..\AgentSession.MCP\AgentSession.MCP.csproj` with `src/AgentSession.MCP.Infrastructure`; added 6 PackageReferences (identities only).
- `benchmarks/AgentSession.MCP.Benchmarks/Program.cs` — replaced obsolete usings, rewrote composition to `AddOnuObservability(configuration).AddAgentSessionInfrastructureTelemetry().AddOutboundHttpClientInstrumentation(...)` + `AddAgentSessionInfrastructure`, migrated `Observability:*` → `OnuObservability:*`.
- `Directory.Packages.props` — added `<PackageVersion Include="Microsoft.Extensions.Logging" Version="10.0.12" />`.
- `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs` — Benchmark role now allows `AgentSession.MCP.Core` + `AgentSession.MCP.Infrastructure`; added `BenchmarkPackages` package-governance set + `EvaluatePackageReferences` arm; removed dead `LegacyProject`/`LegacyExecutable`/`LegacyTests`/`LegacyCompatibilityAssemblies`/`LegacyCompatibilityProjects`/`LegacyTestAssemblies`/`LegacyTestProjects` and their `Classify`/`ClassifyAssembly`/`IsGovernedAssemblyTarget`/`IsTestRole`/`KnownAssemblyName` arms.
- `tests/AgentSession.MCP.IntegrationTests/AgentSession.MCP.IntegrationTests.csproj` — removed `<Compile Include="../../AgentSession.MCP.Tests/McpProcess.cs">` link; rewrote copy target to `CopyWorkerAndStdioHost` that MSBuild-builds both TestWorker and StdioHost (framework-dependent, non-RID) and stages both into `$(OutDir)worker/`. No ProjectReference to StdioHost added.
- `scripts/Test-AgentMemoryObservabilityAssetOwnership.ps1` — line 60 now reads `src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj`.
- `scripts/Measure-AgentMemoryObservability.ps1` — line 10 now points to `benchmarks/AgentSession.MCP.Benchmarks/AgentSession.MCP.Benchmarks.csproj`.
- `tests/AgentSession.MCP.IntegrationTests/CanonicalMemoryTests.cs` — removed dead `using AgentSession.MCP.Tests;`.
- `tests/AgentSession.MCP.IntegrationTests/RepositoryMutationLockTests.cs` — removed the embedded `WorkerProcess` class (duplicate of the moved standalone `WorkerProcess.cs`).

**Moved (git `RM`) + namespace `AgentSession.MCP.Tests` → `AgentSession.MCP.IntegrationTests`**
- `McpProcess.cs` — launch binary `AgentSession.MCP.*` → `AgentSession.MCP.StdioHost.*`; env `Observability__ShutdownFlushTimeoutMilliseconds` → `OnuObservability__ShutdownFlushTimeoutMilliseconds`.
- `WorkerProcess.cs`
- `McpSessionTests.cs`
- `ObservabilityConsumerParityTests.cs` — `Observability__*` → `OnuObservability__*` (see deviation D1).
- `AgentMemoryTelemetrySchemaTests.cs`
- `CollectorIntegrationTests.cs` — `Observability__*` → `OnuObservability__*` (see deviation D1).

**Deleted**
- `AgentSession.MCP.Tests/ThreadSafeCollection.cs` (duplicate already in IntegrationTests).
- `AgentSession.MCP.Tests/AgentSession.MCP.Tests.csproj`.
- Legacy root folders `AgentSession.MCP/`, `AgentSession.MCP.Benchmarks/`, `AgentSession.MCP.TestWorker/`, `AgentSession.MCP.Tests/` (build artifacts + empty dirs; the `.csproj`/`.cs` were already gone or moved).

### Verification results

| Command | Result |
|---|---|
| `dotnet build AgentMemoryMCP.slnx -c Release` | **PASS** — `Build succeeded. 0 Error(s)`, 6 pre-existing NU1510 warnings. `src/AgentSession.MCP.StdioHost/bin/Release/net10.0/AgentSession.MCP.StdioHost.dll` present (plain path, no RID subfolder). |
| `dotnet test tests/AgentSession.MCP.ArchitectureTests -c Release` | **28/28 PASS** (Failed 0, Skipped 0). |
| `dotnet test tests/AgentSession.MCP.UnitTests -c Release` | **41/0 PASS** (Failed 0, Skipped 0). |
| `dotnet test tests/AgentSession.MCP.ContractTests -c Release` | **9/0 PASS** (Failed 0, Skipped 0). |
| `dotnet test tests/AgentSession.MCP.IntegrationTests -c Release` | **183 passed / 5 skipped / 9 failed / 197 total.** Skipped = env-gated collector tests (`AGENT_MEMORY_RUN_COLLECTOR_TESTS`/`AGENT_MEMORY_RUN_COLLECTOR_FAILURE_TESTS` + `AGENT_MEMORY_COLLECTOR_CAPTURE_FILE` unset) and Qdrant/Ollama categories. 9 failures are pre-existing and out of Slice 1 scope — see "Remaining failures" below. |
| `dotnet run --project benchmarks/AgentSession.MCP.Benchmarks -c Release -- 250 <tmp>/out.json` | **PASS (exit 0)** — emitted `BenchmarkResult` JSON with 3 scenarios (`instrumentation_disabled`, `local_json`, `otlp_batch`), all `BudgetPassed: true`. |
| `dotnet publish src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj -c Release -r win-x64 --self-contained true --no-restore -o <tmp>/publish` | **PASS (exit 0)** — self-contained single-file `AgentSession.MCP.StdioHost.exe` (≈104 MB, bundles the runtime) + per-project `.pdb` symbols + `aspnetcorev2_inprocess.dll`. |
| `dotnet pack src/AgentSession.MCP.StdioHost/AgentSession.MCP.StdioHost.csproj -c Release --no-restore -o <tmp>/pack` | **PASS (exit 0)** — base `AgentSession.MCP.0.1.0-beta.nupkg` + per-RID self-contained packages (win-x64/win-arm64/linux-x64/linux-arm64/linux-musl-x64/osx-arm64, 43–46 MB each). Self-containment preserved ⇒ documented pack fallback was **not** needed. |
| `git status --short` | Only intended moves/modifications/deletions plus the three pre-existing guarded items (`.gitignore` staged, `Requirements/standalone-mcp-server-architecture-requirements-dotnet10.md` staged deletion, untracked `Requirements/agent-memory-mcp-enhancement-gaps.BR.md`). All four legacy root folders removed. |

`worker/` staging after build (Step 2 done-when): `tests/AgentSession.MCP.IntegrationTests/bin/Release/net10.0/worker/` contains `AgentSession.MCP.TestWorker.dll` + `AgentSession.MCP.TestWorker.{runtimeconfig,deps}.json` and `AgentSession.MCP.StdioHost.dll` + `AgentSession.MCP.StdioHost.{runtimeconfig,deps}.json`.

### Deviations from the plan (with justification)

- **D1 — OnuObservability config key correction (`MaxExportBatchSize` → `MaximumExportBatchSize`).** The plan instructed a mechanical `Observability__*` → `OnuObservability__*` rename. Reflection against `OnuObservability.Hosting 0.1.0-alpha.10` shows the real option is `MaximumExportBatchSize` (not the legacy shim's `MaxExportBatchSize`), and the package validates `MaximumExportBatchSize ∈ [1, QueueCapacity]`. The mechanical rename left `OnuObservability__MaxExportBatchSize` unbound, so the default batch size exceeded the test's `QueueCapacity=8`, throwing `OptionsValidationException` ("The maximum export batch size must be between 1 and 8."). Corrected in `ObservabilityConsumerParityTests`, `CollectorIntegrationTests`, and the benchmark `Program.cs`. This resolved `PackagedExporterFailureDoesNotChangeMcpResponseAndIsBounded` (now passing). All other renamed keys (`ExporterEnabled`, `Endpoint`, `ExportTraces/ExportMetrics/ExportLogs`, `BatchDelayMilliseconds`, `ExportTimeoutMilliseconds`, `QueueCapacity`, `LogRateLimitBurst`, `ShutdownFlushTimeoutMilliseconds`) matched the new options exactly.
- **D2 — `WorkerProcess.cs` duplicate.** `tests/AgentSession.MCP.IntegrationTests/RepositoryMutationLockTests.cs` already embedded an identical `internal sealed class WorkerProcess` (missed by the plan's reconnaissance). Moving the legacy `WorkerProcess.cs` created a CS0101 duplicate. Kept the standalone moved file (per the plan's explicit "Move") and removed the embedded duplicate from `RepositoryMutationLockTests.cs`.
- **D3 — `CanonicalMemoryTests.cs` dead using.** The file imported `using AgentSession.MCP.Tests;` for the previously *linked* `McpProcess.cs`. After the physical move (same-namespace), the using was removed.
- **D4 — 9 pre-existing IntegrationTests failures left in place (out of scope).** See next section. Fixing them would require regenerating evidence fixtures or changing MCP JSON enum/property serialization / test expectations — both outside Steps 1–3 and/or violating the frozen 26-tool contract and "no storage/record-format change" constraint.

### Remaining failures (pre-existing, not caused by Slice 1)

1. **6 × `CanonicalStorageCompatibilityTests`** (`CheckedInFixtureReadsAndRecoversWithoutFormatMigration` ×5 + `Session_module_reads_captured_state_without_migration_or_provider`). The test hardcodes `MemoryId = "77266ce7a4fe4383aff0d97a311c7e37"`, but the checked-in fixture at `openspec/changes/standalone-mcp-modular-solution-foundation/evidence/baselines/canonical-storage/fixture/repositories/foundation-baseline/AiLearning/short-term/active/2026-10/` contains `d6a3e922a3db49d7a9de140fe550b310.json`. `store.ReadAsync` returns null ⇒ `Assert.NotNull` fails. The fixture and the test constant are both checked in and untouched by Slice 1.
2. **3 × `McpSessionTests`** — monolith-era stdio round-trip expectations vs the modular StdioHost's MCP JSON serialization:
   - `MemoryToolsPersistRecallPromoteAndReviewAcrossRestart`: `memory_get` returns enum `tier` as `"Short"` (PascalCase `JsonStringEnumConverter`), test expects `"short"`.
   - `HostedMaintenancePublishesBoundedRunFieldsWithoutSemanticDecisions`: `memory_status` `structuredContent` does not expose `"lastCleanupAtUtc"` at the casing the test reads (`KeyNotFoundException`).
   - `CompactionToolsRoundTripReviewedSourcesAndRejectIncompleteCoverage`: `memory_mark_reviewed` returns a tool invocation error (`isError: true`), consistent with request-side enum casing (`action: "compact_candidate"`) not matching the modular deserialization.
   These 3 never ran against the modular host before (the legacy `AgentSession.MCP.Tests` project referenced the already-deleted monolith and could not build). They surface pre-existing camelCase/PascalCase JSON drift; resolving them is a coordinator decision (contract vs test), not a Slice 1 mechanical migration item.

### Notes

- NU1510 warnings (`Microsoft.Extensions.Configuration`/`DependencyInjection`/`Hosting` in IntegrationTests) are pre-existing and left untouched — the ArchitectureTests `IntegrationTestPackages` set requires those identities to remain declared.
- The `dotnet pack` self-containment fallback from the plan (`<SelfContained Condition="'$(IsPacking)' == 'true'">true</SelfContained>`) was **not** required: removing build-time `SelfContained` did not regress per-RID self-contained package output.

---

## Slice 1b (IntegrationTests remediation — 9 pre-existing failures)

Implemented 2026-10-17. Scope: fix the 9 pre-existing IntegrationTests failures documented in Slice 1's "Remaining failures". Tests/fixtures only — no production code, tool schema, storage semantics, or record format changed (the 26-tool manifest and canonical storage format remain frozen). The authoritative MCP contract is `evidence/baselines/mcp-discovery.json`; the canonical-storage fixture is `evidence/baselines/canonical-storage/fixture/`.

### Files changed (tests only)

- `tests/AgentSession.MCP.IntegrationTests/CanonicalStorageCompatibilityTests.cs` — aligned the hardcoded `MemoryId` constant to the fixture record that was actually captured (`77266ce7a4fe4383aff0d97a311c7e37` → `d6a3e922a3db49d7a9de140fe550b310`).
- `tests/AgentSession.MCP.IntegrationTests/McpSessionTests.cs` — corrected monolith-era lowercase/snake_case enum expectations to the authoritative PascalCase MCP wire values, and made the `memory_status` maintenance-polling loop tolerant of the modular host's null-omission serialization (added a `IsPopulated` helper).

### Root causes and fixes (per failure)

| # | Test | Root cause | Fix | Result |
|---|---|---|---|---|
| A1 | `MemoryToolsPersistRecallPromoteAndReviewAcrossRestart` | Wire serializes enums PascalCase; `memory_get` returns `record.tier = "Short"` but the test asserted `"short"`. Two non-canonical request literals also existed: `tier = "temp"` (lowercase) and `action = "delete_candidate"` (snake_case; wire enum is `DeleteCandidate`). | `"temp"`→`"Temp"`, assertion `"short"`→`"Short"`, `"delete_candidate"`→`"DeleteCandidate"`. | PASS |
| A2 | `CompactionToolsRoundTripReviewedSourcesAndRejectIncompleteCoverage` | `memory_mark_reviewed` returned `{"isError":true}` because `action = "compact_candidate"` (snake_case) does not deserialize to `ReviewState.CompactCandidate` (wire enum `"CompactCandidate"`). Note: the task's stated hypothesis (lowercase `tier = "short"` not mapping to `MemoryTier.Short`) was disproven by a direct stdio probe — enum deserialization is case-insensitive, so `"short"` maps to `Short`; the real failing enum was the snake_case `action`. `tier` was nonetheless aligned to the canonical `"Short"` per the baseline. | `"short"`→`"Short"`, `"compact_candidate"`→`"CompactCandidate"`. | PASS |
| A3 | `HostedMaintenancePublishesBoundedRunFieldsWithoutSemanticDecisions` | `KeyNotFoundException` on the `memory_status` timestamps. The modular StdioHost **does** host maintenance (`AddAgentMemoryModule` → `AddHostedService<MemoryMaintenanceService>` → `MemoryMaintenancePass`) and populates `lastCleanupAtUtc`/`lastIndexRepairAtUtc`/`lastEmbeddingRunAtUtc`/`lastReconciliationAtUtc` (verified by direct probe). The failure is a timing/serialization mismatch: before the first pass completes the fields are null, and the MCP SDK omits null properties (`WhenWritingNull`), so the field is *absent*, not null, and `GetProperty` throws. | Polling loop + assertions now use a `IsPopulated` helper (`TryGetProperty` + non-null), treating absence as "not yet populated"; also `tier`→`"Short"`, `reviewState`→`"Unreviewed"`, `status`→`"Active"`. | PASS |
| B1 (×5) | `CheckedInFixtureReadsAndRecoversWithoutFormatMigration` (intent/mutation-0/mutation-1/receipt/complete) | Test hardcoded `MemoryId = "77266ce7a4fe4383aff0d97a311c7e37"`; the captured fixture only contains `d6a3e922a3db49d7a9de140fe550b310.json` (and `manifest.json` declares `memoryId = "d6a3e922a3db49d7a9de140fe550b310"`). `store.ReadAsync` returned null ⇒ `Assert.NotNull` failed. | Aligned the `MemoryId` constant to the actual fixture record `d6a3e922a3db49d7a9de140fe550b310`. | PASS ×5 |
| B2 | `Session_module_reads_captured_state_without_migration_or_provider` | Fixture incompleteness (baseline-capture gap from task 1.3). | NOT fixed — see B2 evidence. | FAIL |

### B2 evidence (fixture incompleteness)

The session fixture `sessions/foundation-baseline/foundation-session/coordination/metadata.json` declares `artifactRevisions: { "context": 1 }` and a change `{ "kind": "artifact-updated", "recordId": "context", "revision": 1 }`. The resume path (`src/Modules/Session/AgentSession.MCP.Session/Resume/SessionResumeService.cs:102-135`) reads `coordination/artifacts/{id}.json` for every key in `artifactRevisions` and throws `InvalidDataException("Session artifact index references missing content.")` (line 132-135) when one is absent.

The canonical file `coordination/artifacts/context.json` is **missing from the checked-in fixture**:
- `manifest.json` (the capture index) declares it: `sha256 = "12abf21b0d6bc186a615f70d89f518b312a11b38e2275692324ba151139bc37c"`, `bytes = 449` — but the file was never committed.
- On-disk `coordination/` contains only `metadata.json`, `results/{append,coordinate}.json`, and `snapshots/*.json` (verified by directory listing; no `artifacts/` directory).

The `context` artifact content IS recoverable from the session snapshot chunks (e.g. `snapshots/2011859454df4649b793da75f8cf50ab-0.json` embeds the full serialized `context` artifact — `objective: "Preserve modular-foundation compatibility"`, `planReferences: null`, `constraints: null`, `nextActions: ["Verify restart"]`), but that is snapshot content, not the canonical artifact file the fresh-resume path reads.

**Decision:** this is a baseline-capture completeness issue from task 1.3. The correct fix is (b) **fixture regeneration** (re-capture the baseline to include `coordination/artifacts/context.json`), which is **out of scope** for this remediation. Fabricating the file is prohibited (hard constraint), and option (a) — reducing the test to only the `ListSharedSessions` assertion — would misrepresent the resume contract the test encodes (sequence 3, acknowledgedSequence 3, artifact+task entries, cross-repository `ValidationException`). No production change and no test weakening was performed.

### Verification results

| Command | Result |
|---|---|
| `dotnet build tests/AgentSession.MCP.IntegrationTests -c Release` | **PASS** (0 errors; 6 pre-existing NU1510 warnings). |
| `dotnet test tests/AgentSession.MCP.IntegrationTests -c Release --no-build` | **191 passed / 5 skipped / 1 failed / 197 total.** Skips are env-gated collector + Qdrant/Ollama categories. The 1 failure is B2 (fixture incompleteness), unchanged from before — not a regression. (Slice 1: 183 passed / 5 skipped / 9 failed.) |
| `dotnet test tests/AgentSession.MCP.UnitTests -c Release --no-build` | **41/0 PASS** (unchanged). |
| `dotnet test tests/AgentSession.MCP.ContractTests -c Release --no-build` | **9/0 PASS** (unchanged). |
| `dotnet test tests/AgentSession.MCP.ArchitectureTests -c Release --no-build` | **28/28 PASS** (unchanged). |

### Residual findings (NOT fixed, with classification)

- **B2 — `fixture incompleteness`** (not `stale expectation`, not `real production regression`): the checked-in canonical-storage fixture is missing `sessions/foundation-baseline/foundation-session/coordination/artifacts/context.json`, which its own `manifest.json` declares. Fix = fixture regeneration (out of scope). See B2 evidence above.

No `real production regression` was found. The modular `AgentSession.MCP.StdioHost` is confirmed correct: it hosts the maintenance pass, populates all four `memory_status` timestamps, and emits PascalCase MCP wire enums per the authoritative `mcp-discovery.json` baseline.

---

## Slice 2/3 (Steps 4–7)

Implemented 2026-10-18 against the approved implementation plan. Scope: populate `EndToEndTests` (9.5), add deploy assets (10.1), rewrite CI (10.2), update docs (10.3). The canonical-storage fixture gap was already reconstructed; it was NOT touched.

### Files created

- `tests/AgentSession.MCP.EndToEndTests/HttpHostProcess.cs` — independent-process fixture: launches `dotnet <AgentSession.MCP.Host.dll>` with the `Test-StandaloneMcpHost.ps1` env shape, waits for `/health/live` + `/health/ready`, exposes raw/MCP/SSE helpers, graceful-shutdown, and dispose.
- `tests/AgentSession.MCP.EndToEndTests/NativeProcess.cs` — Windows-only `CreateProcess` (new process group) + `GenerateConsoleCtrlEvent(CTRL_BREAK)` for a graceful stop that never signals the test host; Unix uses SIGTERM.
- `tests/AgentSession.MCP.EndToEndTests/HttpHostEndToEndTests.cs` — the six scenario groups (one fact each) + `CollectorRequiredFact` (env-gated skip) + a `DisableParallelization` collection.
- `deploy/Dockerfile` — multi-stage SDK→aspnet build of `src/AgentSession.MCP.Host`, `EXPOSE 8080`, `ENTRYPOINT ["dotnet","AgentSession.MCP.Host.dll"]`.
- `deploy/compose.yaml` — `host` service (build context = repo root, port 8080, `/data` mount, `/health/live` healthcheck, non-secret local bearer env).
- `deploy/environments/local.env.example` — non-secret placeholders only.
- `.dockerignore` — repo-root Docker build-context exclusions.
- `docs/architecture/project-map.md` — final project map, allowed dependency matrix, module ownership template, registration flow, config reference, local HTTP/stdio commands, storage assumptions, future-module guidance.

### Files modified

- `tests/AgentSession.MCP.EndToEndTests/AgentSession.MCP.EndToEndTests.csproj` — added `BuildHttpHost` `AfterTargets="Build"` MSBuild step (builds `src/AgentSession.MCP.Host`, no ProjectReference).
- `.github/workflows/ci.yml` — full rewrite (see CI summary).
- `README.md` — run command now points at `src/AgentSession.MCP.StdioHost/...`; links the new project map.
- `docs/observability/verification.md` — alpha.9 authoritative TRX now points at `openspec/.../evidence/baselines/verification-results.json`.
- `wiki/Dev/02-solution-architecture.md`, `wiki/Dev/03-startup-configuration-and-dependency-injection.md`, `wiki/Dev/10-semantic-pipeline.md`, `wiki/Dev/11-domain-models-and-contracts.md`, `wiki/Dev/12-security-and-trust-boundaries.md`, `wiki/Dev/15-production-source-catalog.md`, `wiki/Dev/16-test-and-operations-source-catalog.md`, `wiki/Dev/20-build-run-and-demo.md`, `wiki/agent-ai-guidence/02-configuration-and-client-integration.md`, `AiLearning/OPERATIONS.md`, `AiLearning/MCP-CONTRACT.md` — replaced monolith-era run commands/paths with the modular layout; added deprecation note to the stale production catalog.

### Verification results

| Command | Result |
|---|---|
| `dotnet build AgentMemoryMCP.slnx -c Release` | **PASS** — `Build succeeded. 0 Error(s)`, 6 pre-existing NU1510 warnings (IntegrationTests). |
| `dotnet test tests/AgentSession.MCP.EndToEndTests -c Release --no-build` | **PASS — 5 passed / 1 skipped / 0 failed / 6 total.** Skipped = telemetry-export scenario (`CollectorRequiredFact`, no loopback collector). Deterministic scenarios (health, authorized flow, restart continuity, graceful shutdown, shared-storage replica) all pass. |
| `dotnet test tests/AgentSession.MCP.ArchitectureTests -c Release --no-build` | **28/28 PASS** — no regression from the E2E additions (the E2E project adds no ProjectReference; `OtherTest` role + `TestPackages` still hold). |
| `dotnet test tests/AgentSession.MCP.UnitTests -c Release --no-build` | **41/0 PASS** (unchanged). |
| `dotnet test tests/AgentSession.MCP.ContractTests -c Release --no-build` | **9/0 PASS** (unchanged). |
| `docker compose -f deploy/compose.yaml config --quiet` | **PASS (exit 0)** — no daemon required. Rendered config verified: build context = repo root, `/health/live` healthcheck, `/data` mount, non-secret env. |
| `docker build -f deploy/Dockerfile .` | **UNVERIFIED** — not executed (recorded per coordinator directive; see D1). |
| CI YAML syntax | **PASS** — parsed by `yaml.safe_load`; 3 jobs (`verify`, `observability-collector`, `semantic-integration`). Runtime CI execution is **unverified** (cannot run GitHub Actions locally). |
| `dotnet format AgentMemoryMCP.slnx --verify-no-changes` | **NOT CLEAN** — 38 pre-existing whitespace issues in files outside this slice (see D3); 0 issues in the new E2E files. |

### E2E scenario detail

1. **Health/readiness** — `/health/live` + `/health/ready` 200; `/health/ready` body is status-only (`healthy|unhealthy|degraded`) and redacted (no storage root/token/exception).
2. **Authorized flow** — `tools/list` returns 26 unique tools; `memory_status` returns `repositoryId`; 401 for missing/duplicate/malformed/empty/invalid bearer; 429 with `Retry-After ∈ [1,60]` on the 6th pre-auth failure; 403 `repository_mismatch` on `X-Repository-Id` mismatch; all error bodies redacted.
3. **Restart continuity** — `create_or_activate_session` + `memory_remember` against a fixed root, graceful stop, relaunch same root/repo, `memory_get` returns the persisted record (`content`/`tier=Temp`) and `resume_agent_session` returns a valid page.
4. **Graceful shutdown** — clean stop exits within `Host__ShutdownTimeoutSeconds` with exit code 0 and no forced termination (Windows: new-process-group CTRL_BREAK; Unix: SIGTERM).
5. **Telemetry export** — recorded **SKIP/unverified** (no collector; the HTTP host also hard-disables `OnuObservability:ExporterEnabled` in `src/AgentSession.MCP.Host/Program.cs`), never a false success.
6. **Shared-storage replica** — two hosts on different ports, same root/repo; `memory_remember` from one, `memory_get` from the other returns the record (single-host filesystem claim).

### CI YAML summary

- `verify` job (matrix win-x64 `AgentSession.MCP.StdioHost.exe` / linux-x64 `AgentSession.MCP.StdioHost`) runs in order: `dotnet restore AgentMemoryMCP.slnx --force-evaluate` → `./scripts/Test-AgentMemoryObservabilityAssetOwnership.ps1` → `dotnet format AgentMemoryMCP.slnx --verify-no-changes` → `dotnet build AgentMemoryMCP.slnx -c Release --no-restore` → `dotnet test` for UnitTests, ArchitectureTests, IntegrationTests, ContractTests, EndToEndTests → `dotnet publish src/AgentSession.MCP.StdioHost/... -r ${{ matrix.rid }} --self-contained true` → `./scripts/Test-PublishedMcp.ps1` (both 2025-11-25 and 2026-07-28) → `dotnet list AgentMemoryMCP.slnx package --vulnerable --include-transitive` → Docker-capability-gated `docker build -f deploy/Dockerfile .` → upload TRX + artifacts.
- `observability-collector` and `semantic-integration` jobs retained; their `--filter` repointed at `tests/AgentSession.MCP.IntegrationTests/...` (`FullyQualifiedName~CollectorIntegrationTests`, `Category=QdrantIntegration|Category=SemanticIntegration`). The collector job keeps the Docker-unavailable ⇒ `unverified` pattern.
- No `AgentSession.MCP/` or `AgentSession.MCP.Tests/` path remains (grep-confirmed).

### Deviations from the plan (with justification)

- **D1 — Docker status.** The coordinator reported the Docker daemon unavailable; a local probe (`docker info`, `docker ps`) actually showed a responding daemon. Per the directive I did **not** run `docker build` (large SDK/runtime image pull) and recorded it `unverified`. `docker compose config --quiet` was run genuinely (client-side, no daemon) and passed. Note: even with a daemon, the Dockerfile's `dotnet publish` restore depends on the sibling `../OnuObservability/artifacts/packages` NuGet source, which is outside the repo-root build context — a documented deployment prerequisite, not fixed (changing `NuGet.config` would affect the local build).
- **D2 — Telemetry-export scenario.** The HTTP host hard-codes `OnuObservability:ExporterEnabled=false` in its in-memory configuration (`src/AgentSession.MCP.Host/Program.cs`), so a loopback-collector assertion can never succeed for the HTTP host. Recorded as env-gated SKIP (`CollectorRequiredFact`) rather than asserting success.
- **D3 — `dotnet format` gate.** `--verify-no-changes` currently reports 38 pre-existing whitespace violations in files outside Slice 2/3 (Slice-1-moved `tests/AgentSession.MCP.IntegrationTests/{McpProcess,WorkerProcess,MemoryContentPolicyTests,MemoryRecordTests}.cs` plus `src/.../ManagedTransactionStore.cs` and `src/Modules/AgentMemory/.../MemoryRecordValidator.cs`). The new E2E files are format-clean. The CI format step is added per plan but will surface these pre-existing issues until addressed (out of this slice's scope).
- **D4 — MCP request wrapping.** The HTTP MCP surface nests tool arguments under `request` (confirmed by `tools/list` `inputSchema` and `Test-PublishedMcp.ps1`), so the E2E driver's `CallAsync` wraps `arguments = { "request": { ... } }` and `CallWithoutRequestAsync` sends `{}` for `memory_status`/`memory_cleanup`/`memory_rebuild_indexes`. This mirrors the existing `McpProcess` convention.
- **D5 — Readiness probes consume pre-auth permits.** `UseAuthentication` invokes the bearer handler for every request, so unauthenticated `/health/*` probes during the readiness wait consumed pre-authentication permits and caused spurious 429s. The fixture now sends the local bearer token on health probes.
- **D6 — wiki/Dev/15 catalog body.** The production source catalog retains ~65 stale monolith-era file links (marked with a deprecation note pointing to `docs/architecture/project-map.md`). The explicit legacy paths (`AgentSession.MCP/AgentSession.MCP.csproj`, `AgentSession.MCP.Tests/`, `AgentSession.MCP/Program.cs`) were removed; a full per-file relocation of the remaining body links is deferred to avoid fabricating imprecise new paths.

### Remaining risks

- Container build is `unverified`, and the Docker build's OnuObservability restore requires the sibling `../OnuObservability/artifacts/packages` feed to be available in the build context.
- `dotnet format --verify-no-changes` will fail CI until the 38 pre-existing whitespace violations (D3) are fixed.
- `wiki/Dev/15-production-source-catalog.md` still contains monolith-era file links in its body (D6).

---

## Final verification (driver) + review remediation

### Fixture gap resolution
- Reconstructed the missing baseline file \.../coordination/artifacts/context.json\ by serializing the recovered \SharedSessionArtifact\ (\id: context\) with the real \SessionJson.Options\ serializer. Result: **449 bytes, sha256 \12abf21b0d6bc186a615f70d89f518b312a11b38e2275692324ba151139bc37c\** — byte-exact match with \canonical-storage/manifest.json\ (was the last IntegrationTests failure).
- Root cause: the generic \.gitignore\ \rtifacts/\ rule silently excluded \coordination/artifacts/\ at original baseline capture. Added negation \!**/coordination/artifacts/\ (plus \*.env\, \data/\, \deploy/data/\) and verified \context.json\ is now trackable.

### Formatting
- \dotnet format AgentMemoryMCP.slnx whitespace\ fixed 38 pre-existing whitespace issues (2 production files + migrated test files). \dotnet format AgentMemoryMCP.slnx --verify-no-changes\ now passes (exit 0).

### Security / dependency checks (10.4)
- \dotnet list AgentMemoryMCP.slnx package --vulnerable --include-transitive\ → **no vulnerable packages** in any of the 17 projects.
- Secret scan (review lane): no committed secret; \local.env.example\/compose contain placeholders only; \context.json\ is synthetic test data.
- Least-privilege auth: covered by E2E (401/429/403 + redaction) and \CapabilityContractBaselineTests.Capability_descriptors_use_the_approved_operation_scopes\.

### Container (10.1)
- \docker compose -f deploy/compose.yaml config --quiet\ → **exit 0**.
- \docker build -f deploy/Dockerfile .\ → **failed: NU1301** (local source \/OnuObservability/artifacts/packages\ not present in the Docker build context). This is a pre-existing external-feed dependency; documented in \deploy/Dockerfile\ and \docs/architecture/project-map.md\. CI container-build step is \continue-on-error\ and records UNVERIFIED until OnuObservability is published to a reachable feed.

### Review remediation applied
- B1 (blocking): \.gitignore\ now re-includes the fixture \coordination/artifacts/\ directory.
- B2 (blocking): CI \Container build\ step is non-blocking + records UNVERIFIED.
- I2: fixed the two remaining lowercase \	ier\ literals in \McpSessionTests.cs\ (\"short"\→\"Short"\, \"temp"\→\"Temp"\).
- I3/F4/M1: compose healthcheck replaced bash-only \/dev/tcp\ with \curl\ (curl added to the runtime image) and now sends the bearer token.
- M2: E2E fixture \Observability__ExporterEnabled\ → \OnuObservability__ExporterEnabled\.
- M4/F3: added \cap_drop: [ALL]\ to compose.
- Deferred (minor, documented): \USER\/non-root container, fail-closed default token, \.gitattributes\ for the \vents.jsonl\ CRLF drift, and pinning third-party GitHub actions to SHAs.

### Final full matrix (10.5)
| Check | Result |
| --- | --- |
| \dotnet restore AgentMemoryMCP.slnx --force-evaluate\ | passed (exit 0) |
| \dotnet format AgentMemoryMCP.slnx --verify-no-changes\ | passed (exit 0) |
| \dotnet build AgentMemoryMCP.slnx -c Release\ | passed (0 errors; 3 pre-existing NU1510 warnings) |
| ArchitectureTests | 28/28 passed |
| UnitTests | 41/0 passed |
| ContractTests | 9/0 passed |
| IntegrationTests | 192 passed / 5 skipped / 0 failed (skips: collector + Qdrant/Ollama env-gated) |
| EndToEndTests | 5 passed / 1 skipped / 0 failed (skip: telemetry export, no collector) |
| Vulnerability scan | no vulnerable packages |
| Docker build | **unverified** (NU1301 — external OnuObservability feed) |
| 26-tool manifest + storage format | no delta (ContractTests 26-tool + fixture byte-exact) |
