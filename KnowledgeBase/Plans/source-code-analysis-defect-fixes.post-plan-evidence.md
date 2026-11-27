# Post-plan evidence — source_code_analysis defect fixes (Plan B)

Status: **executed 2026-11-06**.

## Gate B1 — semantic foundation

- [x] `get_compilation_diagnostics(LoanModuleDM)` on `C:\Git\MIDALoans`: **0 errors, 0 infrastructure
      errors** after per-target reference packs, NuGet assets, implicit/global usings, and transitive
      project references were wired.
- [x] `code_search("LoanModuleFunctionalities", projectFilter:"LoanModuleSL")` returns a concrete
      symbol with project/file/line.
- [x] `search_code_text("DbContext", fileFilter:"*.cs")` returns hits.
- [x] `resolve_service_implementation("ILinkService")` returns `LinkService`.
- [x] `get_dbcontext_model()` returns 6 contexts; contexts with zero statically resolved entities now
      carry an explicit warning instead of silently looking complete.
- [x] Missing/corrupt `project.assets.json` produces `project_not_restored`/warning and falls back
      to framework reference packs.

## Gate B2 — honest envelope

- [x] Empty results use `status:"not-found"`, `confidence:"low"`, and a reason.
- [x] Degraded results use `status:"degraded"` and include readiness warnings.
- [x] Invalid/ambiguous identifiers return typed `symbol_not_found` / `ambiguous_symbol` /
      `invalid_path` errors.
- [x] Diagnostics are deduplicated, summarized, paged, and split infrastructure vs user code.
- [x] `get_file_content` envelope truncation matches `data.truncated`; `totalLines`/`nextStartLine`/
      `sha256` are returned.

## Gate B3 — navigation and search

- [x] Symbols in non-first projects are found (symbol index spans all projects).
- [x] Documentation IDs, fully qualified display keys, simple names, and `file` + `line` resolve.
- [x] `code_symbol(includeSource:true)` returns source; `includeTests:true` returns related tests.
- [x] `fileFilter:"*.cs"` and glob patterns are supported.
- [x] `search_code_text` no longer returns false-empty for `*.cs`.

## Gate B4 — graph, impact, Git

- [x] Call graph returns nodes/edges and bounded data flow.
- [x] Impact entries use real enclosing symbol keys; direct/transitive deduping preserves
      relationship distinctions.
- [x] Git supports worktrees, untracked files, invalid revisions, and non-repos with typed errors.
- [x] No misleading “not a Git repository” message in a valid repo.

## Gate B5 — ASP.NET/EF

- [x] Routes + authorization + controller grouping are returned; mapper/non-controller files are
      filtered.
- [x] Endpoint trace resolves route or controller/action to handler; services/database/auth flags
      are honored.
- [x] EF operations require semantic EF receivers; `List<T>.Add`/test-only rows are excluded by
      default; filters/paging work.
- [x] Configuration usage checks semantic configuration receivers; computed keys warn; DTO
      indexers are ignored.

## Gate B6 — regression/docs/operations

- [x] `dotnet build AgentMcpHelper.slnx --nologo` → **0 errors**.
- [x] SourceCodeAnalysis tests → **178 passed / 0 failed**.
- [x] Contract tests → **9/9**; Unit tests → **41/41**.
- [x] Module line coverage → **90.2%**.
- [x] `AGENTS.md`, `Requirements/Roslyn_MCP_Implementation_Requirements.md`, wiki, and
      `docs/architecture/source-code-analysis-runtime-strategy.md` updated.
- [x] No `.GetAwaiter().GetResult()` remains in the SCA module; Roslyn/Git work is async.
- [x] Cold-start concurrency: `SolutionWorkspace` uses a single-flight `Lazy` compilation cache and
      a bounded `SemaphoreSlim` (1–2 compiles); readiness uses bounded parallelism; concurrent
      compilation test passes.
- [x] Host warmup runs at start and periodically refreshes at
      `SourceCodeAnalysis:RefreshIntervalMinutes` (minimum 15). While warming, semantic tools return
      `analysis_warming` with an approximate retry hint instead of blocking.
- [x] Workspace acquisition uses `Monitor.TryEnter` with a configurable timeout.

## Live evidence (`C:\Git\MIDALoans`)

- `get_compilation_diagnostics(LoanModuleDM)` → 0 errors.
- `code_search` → 2 hits across `ModuleTests` and `LoanModuleSL`.
- `search_code_text` → 5 hits.
- `code_symbol` → resolution ok, source returned.
- `get_file_content` → correct 11 lines; truncation/next-line metadata.
- `get_method_call_graph` → 21 nodes / 20 edges.
- `search_runtime_routes` → 1 route; authorization present.
- `trace_endpoint_execution` → endpoint + handler nodes and edges.
- `get_service_registrations` → 1 registration; `resolve_service_implementation` → `LinkService`.
- `find_database_operations("Installment")` → 4 operations, 0 test-project rows.
- `find_configuration_usage("Connection")` → 2 real config keys.
- `trace_exception_flow("BadRequestException")` → 10 throw / 2 catch / 1 handler sites.

## Residual limits

- `get_dbcontext_model` can only resolve entities declared in source; contexts inherited from
  packages may show zero entities, now with a warning.
- Generated-source-dependent partial methods/source-generator output can keep individual projects
  degraded; diagnostics/readiness report that explicitly.
