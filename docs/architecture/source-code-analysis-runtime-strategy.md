# Source-code-analysis runtime strategy: speed, accuracy, consistency

## Why large solutions were slow

The server originally compiled projects repeatedly, added every runtime DLL as a metadata
reference, and scanned all projects for every symbol query. On a 41-project solution that produced:

- duplicate/invalid references (`CS0009`, `CS1704`) and false empty results;
- repeated `GetSymbolsWithName` scans for each search/resolve;
- full-solution readiness work even for source-only tools;
- blocking `.GetAwaiter().GetResult()` calls on Roslyn async APIs.

## Current strategy

### 1. One snapshot, one compiled view

`SolutionWorkspace` owns the solution fingerprint and a `ProjectId → Compilation` cache. Every
service that needs a compilation uses `SolutionWorkspace.GetCompilationAsync`, so the same
snapshot reuses the same compilation instead of recompiling per tool.

### 2. Per-project references, not host references

`ReferenceAssemblyResolver` builds a managed-only, per-target-framework reference set from:

- installed `Microsoft.NETCore.App.Ref` / `Microsoft.AspNetCore.App.Ref` /
  `Microsoft.WindowsDesktop.App.Ref` packs;
- `obj/project.assets.json` compile assets;
- explicit managed `Reference` paths.

It filters native DLLs with `PEReader.HasMetadata`, de-duplicates by assembly name using the highest
assembly version, and never adds host `AppDomain` assemblies by default. This is what removes the
`DateTime`/`List<>`/`CS1704` wall.

### 3. Implicit usings are synthesized, not read from `obj`

`GlobalUsingsProvider` creates the SDK implicit usings (`System`, `System.Linq`, Web/Worker
namespaces) and honours explicit `<Using Include/Remove>` items. It adds a synthetic
`__sca_global_usings.g.cs` document, so no writes to the target repository are required.

### 4. Readiness is honest and cacheable

`AnalysisReadinessService` caches one result per `(snapshot, projectFilter)` and compiles projects
with bounded parallelism (max 4). A filtered search compiles only the matching project for
readiness. Source-only tools (`search_code_text`, `get_file_content`, route/exception scanning)
use a synchronous basic status and do not force a full semantic build.

### 5. One symbol index per snapshot

`CodeSearchService` builds a symbol index once per snapshot (or per `projectFilter`) and reuses it
for name search and key resolution. It accepts documentation IDs, display signatures, and simple
names. Ambiguous names return candidates instead of a fake symbol.

### 6. Async throughout

Roslyn and Git operations are async (`GetCompilationAsync`, `GetSemanticModelAsync`,
`GetSyntaxRootAsync`, `Process.WaitForExitAsync`). No service blocks a thread with
`.GetAwaiter().GetResult()`.

### 7. Once-per-day warmup, child-process isolation, and memory governance

`SourceCodeAnalysisWarmupService` warms the snapshot at host start and then once per
`SourceCodeAnalysis:WarmupIntervalHours` (default 24). A snapshot already warmed inside the interval
is adopted from persisted fragments instead of being rebuilt. The heavy build runs in a short-lived
child process (`--warmup-only`), so the stdio host keeps a low idle footprint instead of holding the
Roslyn compilation graph.

- Warmup persists project metadata, readiness, and a symbol index as fragments under
  `<SolutionRoot>/.tmp/sca/snapshots/<snapshotId>/` (Brotli-compressed when large, atomically
  written, retention-limited).
- `force_warm_up` returns immediately with `started`, `in-progress`, `cooldown`, or `degraded`.
  A warmup already running returns `in-progress`; a warmup completed inside
  `MinimumForceWarmupCooldownMinutes` (default 30) returns `cooldown` unless `bypassCooldown` is set.
- After warmup the host releases cached artifacts. `AnalysisMemoryGovernor` then releases the
  least-recently-used artifacts when they exceed `IdleReleaseMinutes`, `MaxCachedAnalysisMb`, or the
  `MemoryHighWatermarkMb` ceiling, and runs a compacting collection after an eviction.
- Tools serve catalog/search results from persisted fragments without a live compilation. Semantic
  tools rehydrate on demand and are evicted again when idle.
- `AnalysisWarmupState` exposes `ReadyPersisted` so fragment-backed tools remain available while the
  live workspace is not loaded.

While a warmup is running, semantic tools return an `analysis_warming` error with an approximate
retry delay instead of blocking the stdio request thread. Workspace acquisition uses
`Monitor.TryEnter` with a configurable timeout (`WorkspaceLockTimeoutSeconds`, default 5s).

### 8. Status is part of the contract

Every SCA result carries:

- `status`: `ok`, `partial`, `degraded`, `not-found`, `unavailable`, or `error`;
- `confidence`: high only for concrete, non-degraded results;
- `warnings`: the reason an empty/degraded result is empty/degraded;
- `snapshotId`: which source state produced it.

Empty data is never reported as high confidence. Invalid or ambiguous identifiers return typed
`Error.Code` values.

## Operational guidance for agents

- Call `get_solution_overview(includeReadiness: true)` once to establish trust.
- On large solutions, pass `projectFilter` to `code_search`, `search_code_text`, and
  `get_compilation_diagnostics` to scope work.
- Use `code_symbol` for one symbol; use `code_search` only to discover the key.
- Treat `status:"degraded"` as “use the data with the listed caveats”, not as proof of runtime
  behavior.
- Use `get_compilation_diagnostics` when semantic results look unexpectedly empty.
