# Source-code-analysis memory and warm-up strategy

## Problem

The SCA host held live Roslyn `Solution`/`Compilation` objects and a full symbol index for the
lifetime of the process, and refreshed them every 15 minutes. On a large repository the host settled
around **1.29 GB working set** and kept re-warming, which is wasteful for a stdio tool host.

## Design

### 1. Warm once per snapshot per day

`SourceCodeAnalysisWarmupService` runs at startup and then on a `PeriodicTimer` of
`WarmupIntervalHours` (default 24). `WarmupCoordinator` compares the persisted manifest snapshot id
and completion time:

- same snapshot warmed less than `WarmupIntervalHours` ago → adopt persisted fragments, skip work;
- new snapshot or interval elapsed → warm once.

### 2. Warm in a short-lived child process

`ProcessWarmupExecutor` launches the same host assembly with `--warmup-only` and passes the parent
snapshot id, solution root, repository id, and fragment settings. The child runs `SnapshotBuilder`,
writes fragments, and exits. The OS reclaims all compilation and metadata memory; the long-lived
stdio host never holds it.

The parent stays responsive during warm-up and returns `analysis_warming` for semantic tools until
the snapshot is ready.

### 3. Persist rehydratable fragments

Fragments live under `<SolutionRoot>/.tmp/sca/snapshots/<snapshotId>/`:

```text
manifest.json              # schema, snapshot id, warm-up timestamps, fragment list + hashes
projects.json(.br)         # project metadata and source-file list
readiness.json             # readiness/status diagnostics
symbols.json(.br)          # serialized symbol index
```

Properties: schema version, atomic temp→move writes, SHA-256 per fragment, Brotli for fragments
≥ 64 KB, retention of the most recent `SnapshotFragmentRetention` snapshots. `.tmp`, `.worktrees`,
`publish`, `bin`, `obj`, and similar trees are excluded from discovery and fingerprints.

### 4. Load only what a tool needs

`CodeSearchService` serves `code_search` from `symbols.json` when the live workspace is not loaded.
`AnalysisReadinessService` serves persisted readiness for unfiltered readiness. Catalog and search
tools therefore work after memory release. Semantic tools (`code_symbol`, call graph, endpoint
trace, change impact, compilation diagnostics) rehydrate the workspace on demand.

### 5. Background memory governor

`AnalysisMemoryGovernor` runs every `MemoryReclaimIntervalSeconds` (default 30) and releases
least-recently-used artifacts when:

- an artifact is idle longer than `IdleReleaseMinutes` (default 5),
- the estimated analysis cache exceeds `MaxCachedAnalysisMb` (default 256),
- the process working set exceeds `MemoryHighWatermarkMb` (0 = auto, 10% of available memory).

`SolutionWorkspace.ReleaseSnapshot` clears compilations, disposes the `AdhocWorkspace`, and clears
the reference resolver cache (which otherwise retains native metadata). `MemoryReleaseController`
then runs one compacting collection with LOH compaction.

### 6. Force warm-up tool

`force_warm_up(bypassCooldown = false)`:

- warm-up already running → `in-progress` with a retry hint;
- last warm-up completed inside `MinimumForceWarmupCooldownMinutes` (default 30) → `cooldown` with
  `lastCompletedAtUtc` and `nextAllowedAtUtc`;
- otherwise → `started` and the warm-up runs in the background.

## Configuration

```jsonc
{
  "SourceCodeAnalysis": {
    "WarmupIntervalHours": 24,
    "MinimumForceWarmupCooldownMinutes": 30,
    "MaxWarmupDurationMinutes": 30,
    "WarmupRetryAfterSeconds": 30,
    "ReleaseMemoryAfterWarmup": true,
    "ForceGcAfterRelease": true,
    "IdleReleaseMinutes": 5,
    "MemoryReclaimIntervalSeconds": 30,
    "MemoryGovernorEnabled": true,
    "MemoryHighWatermarkMb": 0,
    "MaxCachedAnalysisMb": 256,
    "EnableSnapshotFragments": true,
    "SnapshotFragmentRetention": 3,
    "FingerprintCacheSeconds": 5
  }
}
```

The host uses workstation GC with `System.GC.ConserveMemory=3` and `System.GC.RetainVM=false` so the
small stdio process returns memory promptly.

## Validation

Measured on this repository (38 analyzed projects after excluding `.worktrees`/`.tmp`):

| Metric | Before | After |
| --- | ---: | ---: |
| Long-lived host working set | ~1.29 GB | ~75 MB |
| Warm-up location | in-process | child process (exits) |
| Warm-up cadence | every 15 min | once per snapshot per 24h |
| Fragments | none | `projects`, `readiness`, `symbols` |

`dotnet test tests/AgentSession.MCP.SourceCodeAnalysis.Tests` → 190 passed.
