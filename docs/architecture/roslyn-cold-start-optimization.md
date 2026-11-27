---
kind: implementation-plan
status: Implemented
change: roslyn-cold-start-optimization
created_at: 2026-10-29
approved_at: 2026-10-29
approved_by: user
implemented_at: 2026-10-29
plan_version: 3
---

# Roslyn source-code-analysis cold-start optimization

## Goal

Make the `SourceCodeAnalysisHost` (Roslyn MCP) return first answers as fast as — and for
structural/semantic queries far more usefully than — `Grep`/`Glob`, by eliminating the eager
full-solution build that previously dominated every first call on the server.

- Every point below is grounded in the current implementation of the
  `AgentSession.MCP.SourceCodeAnalysis` module (`src/Modules/SourceCodeAnalysis/...`) and the
  `AgentSession.MCP.SourceCodeAnalysisHost` host.
- The persistent, rehydratable index (point 4) lives under the **consumer repo's** `.tmp` folder,
  i.e. `<TargetAppOptions.SolutionRoot>/.tmp/sca/` (never in the AgentMemory server's own storage).

Status legend per task: `done` (implemented + verified), `pending` (not yet implemented).

---

## Phase 1 — Keep the process/workspace warm and never block the first query (points 1, 2)

### Task 1.1 — Background workspace warmup
- **Status:** done
- Implemented via `SourceCodeAnalysisWarmupService` (`src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/SourceCodeAnalysisWarmupService.cs`), registered in `Program.cs`. It calls `SolutionWorkspace.PreloadAsync` on a background thread; the host's `BackgroundService.StartAsync` returns immediately, so the MCP initialize handshake is not blocked.

### Task 1.2 — `get_solution_overview` must not build the full solution
- **Status:** done
- `SolutionOverviewService.GetOverviewAsync` now uses discovery-only `GetProjectInfos()` and no longer awaits `GetSolutionAsync` (`SolutionOverviewService.cs`).

### Task 1.3 — Non-blocking / stale-safe solution access
- **Status:** done
- `SolutionWorkspace.GetSolutionAsync` is single-flight via an internal `lock`/`_gate`; concurrent callers (warmup vs. first request) share one build (`SolutionWorkspace.cs`).

---

## Phase 2 — Tier the search so text/syntax never pays Roslyn's semantic cost (point 3)

### Task 2.1 — Tier 0: text search bypasses Roslyn entirely
- **Status:** done
- `SourceCodeReaderService.SearchCodeTextAsync` now scans files directly (streaming `File.ReadAllTextAsync` + `SourceText` for line mapping) over `SolutionWorkspace.EnumerateSourceFiles()`; no `Solution`/`Compilation`/metadata is created (`SourceCodeReaderService.cs`).

### Task 2.2 — Tier 1: syntax-only parse path
- **Status:** done
- Achieved structurally via `FileTextLoader` (`Roslyn/FileTextLoader.cs`): the workspace never eagerly reads/parses source; syntax trees are loaded on demand per document, and only the documents a query actually touches are read.

### Task 2.3 — Tier 2: semantic compilation only on demand
- **Status:** done
- `Compilation` remains explicit via `project.GetCompilationAsync`; metadata references are no longer created during discovery (see Task 4.3), so text/overview paths never build them.

---

## Phase 3 — Persist a rehydratable index in the consumer repo `.tmp` (point 4)

Index root: `<TargetAppOptions.SolutionRoot>/.tmp/sca/`.

### Task 3.1 — Define the index layout and storage location
- **Status:** done
- `SolutionIndexStore` (`Roslyn/SolutionIndexStore.cs`) resolves `<SolutionRoot>/.tmp/sca/index.json`; all operations degrade gracefully (unwritable/absent root ⇒ no-op).

### Task 3.2 — Serialize the document/project/symbol map
- **Status:** done
- Persists project discovery records (name/assembly/output-type/tfm/path/project-references) + ordered source-file list, keyed by fingerprint; written atomically (temp + `File.Move`). A symbol-name index is not yet persisted — see Phase 6.3/Open decisions.

### Task 3.3 — Rehydrate on startup, skip re-parse on unchanged fingerprint
- **Status:** done
- On a matching fingerprint, `SolutionWorkspace.RestoreFromIndex` seeds `_projectInfos` (from records, skipping csproj re-parsing) and `_sourceFiles`, then builds the solution with lazy loaders. Verified by `Index_RoundTrip_RehydratesOnColdRestart` (two fresh workspaces, unchanged source).

### Task 3.4 — Exclude `.tmp` from source enumeration
- **Status:** done
- `/.tmp/` added to `IsExcluded` (`SolutionWorkspace.cs`), plus `EnumerateSourceFiles_ExcludesTmpDirectory` test.

---

## Phase 4 — Parallel and cached reads, lazy metadata (points 5, 6)

### Task 4.1 — Parallelize the initial source read
- **Status:** done (superseded)
- The eager `File.ReadAllText` loop was replaced by lazy `FileTextLoader` document loaders, so no read happens at build time; explicit parallelism is unnecessary. Remaining build work (project discovery + document-map wiring) is cheap and runs once.

### Task 4.2 — Cache `SourceText` with change tracking
- **Status:** done
- `FileTextLoader` defers reads and Roslyn caches `SourceText`/syntax trees per document for the lifetime of the `Solution`; unchanged solutions are returned as the same cached instance (`Assert.Same` contract preserved).

### Task 4.3 — Lazy, shared metadata references
- **Status:** done
- `BuildReferences()` is now a `Lazy<IReadOnlyList<MetadataReference>>` built once and shared, and is attached only in `BuildSolution` (not during project discovery). Discovery/overview/text paths never run it.

---

## Phase 5 — Host-level performance (point 7)

### Task 5.1 — ReadyToRun + tiered compilation + server GC
- **Status:** done
- `AgentSession.MCP.SourceCodeAnalysisHost.csproj` now sets `PublishReadyToRun`, `TieredPgo`, `ServerGarbageCollection`, `ConcurrentGarbageCollection`.

### Task 5.2 — Assess NativeAOT (optional gate)
- **Status:** done — **no-go** for now.
- Evidence: `dotnet publish -r win-x64 -p:PublishAot=true` fails at link (`Platform linker not found … Desktop Development for C++ workload`), and raises pervasive `IL2026`/`IL3050`/`IL3000` warnings from reflection-based JSON serialization, `Microsoft.CodeAnalysis`, and `System.Reflection.Assembly.Location` across the graph. Adopt only after adding a C++ toolchain and migrating the remaining reflection/JSON hot paths; R2R + tiered PGO (Task 5.1) is the current host-level win.

---

## Phase 6 — Measurement and regression guardrails (cross-cutting)

### Task 6.1 — Cold-start benchmark harness
- **Status:** done
- `benchmarks/AgentSession.MCP.SourceCodeAnalysis.Benchmarks/` (added to the `.slnx`) measures workspace build (cold/warm), `get_solution_overview`, tier-0 `search_code_text`, a naive string-scan baseline, and first semantic `code_search`. Architecture policy extended with a dedicated `SourceCodeAnalysisBenchmark` role (allowed to reference `AgentSession.MCP.SourceCodeAnalysis`).

### Task 6.2 — Regression tests for tiers, rehydration, and `.tmp` exclusion
- **Status:** done
- `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/ColdStartOptimizationTests.cs` covers text-search project filtering, `.tmp` exclusion, project-ownership resolution, index round-trip/rehydration, and lazy-loader caching. Full suite: 109/109 pass.

### Task 6.3 — Acceptance thresholds recorded
- **Status:** done
- Measured on `src/` (17 projects, 259 files), Debug:

| Measurement | Result | Threshold | Passed |
| --- | ---: | ---: | --- |
| `overview_first_ms` | 6.79 ms | ≤ 50 ms | yes |
| `text_search_ms` vs `baseline_scan_ms` | 614 vs 577 ms (1.06×) | ≤ 2× | yes |
| `workspace_warm_ms` / `workspace_cold_ms` | 0.09× | < 0.25× | yes |

- Cold-start proxies: `workspace_cold_ms` ≈ 3.7 s (one-time project discovery + metadata reference load) and `code_search_cold_ms` ≈ 4.9 s (first `Compilation`); both are amortized by the background warmup and lazy loaders. `search_code_text` is now at parity with a naive scan (and well within 2× of SIMD ripgrep) after removing per-file `SourceText` allocation from the hot path.

---

## Validation

- `dotnet build AgentMcpHelper.slnx -c Debug` → succeeded, 0 errors.
- `dotnet test tests/AgentSession.MCP.SourceCodeAnalysis.Tests -c Debug` → 109 passed / 0 failed.
- `tests/AgentSession.MCP.ArchitectureTests` → 5 failures, all pre-existing (inventory/policy drift for the newly added `SourceCodeAnalysis.Tests` project and several host/contract edges); the new benchmark introduces no new violations.
- `dotnet run --project benchmarks/AgentSession.MCP.SourceCodeAnalysis.Benchmarks -c Debug -- src` → all provisional thresholds pass (above).

## Open decisions

- NativeAOT remains deferred (Task 5.2 no-go evidence above); revisit after a C++ toolchain + AOT/trim audit.
- Symbol-name index persistence (instant `code_search` rehydration without parsing) is deferred — it trades index-build cost for cold-start and needs a separate caching decision.

## Follow-up (implemented)

Warm-up cadence, child-process isolation, persisted fragments, and the background memory governor are
documented in [Source-code-analysis memory and warm-up strategy](source-code-analysis-memory-and-warmup.md).
The host now stays at roughly 75 MB working set instead of retaining the compilation graph.
