---
kind: implementation-plan
status: Implemented
scope: tool-merge
change: source-code-analysis-tool-merge
task: merge-source-code-analysis-duplicate-tools
created_at: 2026-11-06
plan_version: 1
approved_by: user
approved_at: 2026-11-06
implemented_at: 2026-11-06
sequence: 2
---

# Plan A — Merge duplicate `source_code_analysis` capabilities (24 → 16)

## Goal

Collapse the remaining duplicate tools into one tool per user question, without changing the
semantic engine. The root-cause fixes belong to Plan B.

**Surface after this plan: 16 tools.**

| Keep | Absorb | Why they are one question |
|---|---|---|
| `code_symbol` | `code_symbol_at`, `get_source_code` | One symbol, addressed by key or `file` + `line`; source is a field, not a tool. |
| `get_method_call_graph` | `trace_method_data_flow` | Same symbol resolution and node/edge shape; data flow is a flag. |
| `analyze_change_impact` | `get_changed_symbols`, `analyze_diff_impact` | "What does this change touch?" accepts a symbol key or a Git base revision. |
| `trace_endpoint_execution` | `trace_endpoint_to_services`, `trace_endpoint_to_tables` | One question: what happens when this endpoint is called? |
| `search_runtime_routes` | `search_controller_actions` | Same route catalog; controller summary is a grouping option. |
| `search_runtime_routes` | `get_endpoint_authorization` (removed in Plan C) | Authorization is route metadata, not a separate endpoint catalog. |
| `code_symbol` | `find_tests_for_symbol` (removed in Plan C) | Related tests are a field on one symbol. |

Deliberately **not** merged: `search_code_text` stays separate from `code_search`. Text search is a
Tier-0 source scan with a different shape and cost profile; merging it would force an awkward union
result and would lose the fast path. This is an own-review decision, not a report mandate.

Plan A removes these 8 additional tools after Plan C:
`code_symbol_at`, `get_source_code`, `trace_method_data_flow`, `get_changed_symbols`,
`analyze_diff_impact`, `trace_endpoint_to_services`, `trace_endpoint_to_tables`,
`search_controller_actions`. **24 − 8 = 16.**

## Changes

### `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/SourceCodeAnalysisToolNames.cs` — Modify

**Why (rule 6):** The public surface must contain exactly the 16 kept names.

**Done when:** Delete the 8 merged names; keep only:

`get_solution_overview`, `get_file_content`, `code_search`, `code_symbol`,
`search_code_text`, `get_method_call_graph`, `search_runtime_routes`,
`trace_endpoint_execution`, `get_service_registrations`,
`resolve_service_implementation`, `get_dbcontext_model`, `find_database_operations`,
`analyze_change_impact`, `get_compilation_diagnostics`, `trace_exception_flow`,
`find_configuration_usage`.

### `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/SourceCodeAnalysisTools.cs` — Modify

**Why (rule 1, 6):** Tool names must describe the merged interaction, not the old split.

**Contract impact:** Breaking input-shape change for merged tools; document each migration.

**Done when:**

- `code_symbol` signature becomes
  `CodeSymbol(string? symbolKey, string? file, int line, bool includeSource, bool includeTests, int limit, CancellationToken)`.
  Exactly one of `symbolKey` or `file`+`line` is required; `includeSource` replaces
  `get_source_code`; `includeTests` replaces `find_tests_for_symbol`.
- `get_method_call_graph` gains `direction`, `includeDataFlow`, and
  `includeInterfaceImplementations`; `includeDataFlow` replaces `trace_method_data_flow`.
- `analyze_change_impact` accepts `symbolKey?` and `baseRevision?`; when `baseRevision` is supplied
  it returns changed symbols as well as impacts, replacing `get_changed_symbols` and
  `analyze_diff_impact`.
- `trace_endpoint_execution` accepts either `httpMethod`+`route` or `controller`+`action`, plus
  `includeServices`, `includeTables`, `includeDatabase`, and `includeAuthorization`; replaces the
  two `trace_endpoint_to_*` tools.
- `search_runtime_routes` gains `controllerFilter`, `httpMethod`, `includeAuthorization`, and
  `groupByController`; replaces `search_controller_actions` and absorbs endpoint authorization.
- Every merged description names the removed tool it replaces and its new flags.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis.Contracts/Capabilities/ISourceCodeAnalysisCapabilities.cs` — Modify

**Why (rule 6):** The capability interface must expose the merged signatures, not the old methods.

**Done when:** The 8 old methods are removed; the merged methods use the signatures above; no
`CodeSymbolAt`, `GetSourceCode`, `TraceMethodDataFlow`, `GetChangedSymbols`, `AnalyzeDiffImpact`,
`TraceEndpointToServices`, `TraceEndpointToTables`, or `SearchControllerActions` remains.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Capabilities/SourceCodeAnalysisCapabilities.cs` — Modify

**Why (rule 6):** Map the merged capability calls and delete the old wrappers.

**Done when:**

- `CodeSymbol` delegates to `CodeSearchService` with key-or-position resolution.
- `GetMethodCallGraph` optionally requests data flow from the existing `DataFlowService`.
- `AnalyzeChangeImpact` selects symbol mode or diff mode.
- `TraceEndpointExecution` accepts include flags and populates service/table/auth phases.
- `SearchRuntimeRoutes` returns route metadata plus grouped controller summaries.
- No removed method remains; no duplicate audit entry is emitted for a merged call.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis.Contracts/SourceCodeAnalysisDtos.cs` — Modify

**Why (rule 4, 6):** Merged results need combined shapes without breaking existing DTO consumers.

**Done when:**

- Add `CodeSymbolResultDto(Tree, Resolution, Source, RelatedTests)`.
- Extend `CodeSymbolInfoDto`/`CodeSymbolTreeDto` with optional project/assembly/match metadata.
- Add `RouteInfoDto` and a grouped controller summary DTO.
- Add optional `DataFlow` on `MethodCallGraphDto`.
- Add `ChangeImpactReportDto` containing `ChangedSymbols`, `DirectImpacts`, `TransitiveImpacts`,
  and `UnmappedFiles`.
- Extend `EndpointExecutionTraceDto` with optional `Authorization` metadata.
- Keep old fields where they are still meaningful; additive `init` properties only.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/CodeSearchService.cs` — Modify

**Why (rule 4, 6):** It currently owns `ResolveSymbolAtAsync` (`:107-124`) and the symbol tree
(`:42-105`), the two capabilities being merged into `code_symbol`.

**Done when:**

- `GetSymbolAsync(symbolKey?, file?, line?, includeSource, includeTests, limit, ct)` handles both
  addressing modes and returns `CodeSymbolResultDto`.
- `GetSymbolTreeAsync` remains the relationship builder; source extraction reuses
  `SourceCodeReaderService` rather than duplicating line logic.
- `ResolveSymbolAtAsync` becomes internal or is folded into the new method.
- `includeTests` uses `TestDiscoveryService.FindTestsAsync` until Plan B upgrades it to semantic
  reference matching.
- Unknown/ambiguous inputs return a typed resolution; never a null result.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/CallGraphService.cs` — Modify

**Why (rule 6):** It is the merge target for `trace_method_data_flow`.

**Done when:**

- Add optional `includeDataFlow` to the graph request; when true, call `DataFlowService` for the
  root symbol and attach bounded flows.
- Add `direction` and interface-implementation flags to the request shape.
- Preserve the existing graph behavior; Plan B fixes resolution and evidence.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/ChangeImpactService.cs` — Modify

**Why (rule 6):** It already implements `GetChangedSymbolsAsync`, `AnalyzeChangeImpactAsync`, and
`AnalyzeDiffImpactAsync`; merge them behind one capability.

**Done when:**

- Add `AnalyzeAsync(symbolKey?, baseRevision?, maxDepth, includeTests, includeEndpoints,
  includeEntities, limit, ct)` returning `ChangeImpactReportDto`.
- Symbol mode delegates to `AnalyzeChangeImpactAsync`; diff mode maps changed symbols and impacts.
- `GetChangedSymbolsAsync` and `AnalyzeDiffImpactAsync` become private helpers.
- Plan B fixes the file-path-as-symbol-key and Git defects; Plan A only changes the public shape.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/EndpointTraceService.cs` — Modify

**Why (rule 6):** It is the merge target for the two endpoint-to-* tools.

**Done when:**

- Accept route or controller/action.
- Add `includeServices`, `includeTables`, `includeDatabase`, `includeAuthorization` flags.
- Reuse `ServiceRegistrationService`, `DbContextModelService`, and `EndpointCatalogService`; do not
  duplicate their scans.
- Plan A only wires the flags; Plan B fixes transitive DI, symbol identity, and DB scoping.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/EndpointCatalogService.cs` — Add

**Why (rule 6):** `search_controller_actions`, `search_runtime_routes`, and the removed
`get_endpoint_authorization` are one catalog with filters and optional authorization.

**Done when:**

- Wrap the existing `IControllerScanner` for generated routes and add a semantic controller/minimal
  API scan for the rest.
- Return `RouteInfoDto` with controller/action/project/authorize/allow-anonymous/policies/roles.
- Support `groupByController` for the absorbed `search_controller_actions` behavior.
- Plan B replaces the heuristic controller detection and route-token handling.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/AuthorizationService.cs` — Remove after absorption

**Why (rule 6):** Its capability is now part of route metadata. Keeping it invites a future
duplicate tool.

**Done when:** The service file and DI registration are deleted after `EndpointCatalogService` can
produce authorization metadata; no retained tool references it.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Catalog/DependencyScanner.cs` — Remove after absorption

**Why (rule 6):** Its two public trace methods are merged into endpoint trace; the dependency graph
tool was removed in Plan C.

**Done when:** `TraceEndpointToServices`, `TraceEndpointToTables`, and
`GetControllerDependencyGraph` are deleted; the service and `IDependencyScanner` registration are
removed if nothing else uses them. If Plan B needs a fallback, keep it internal and document it as
heuristic, not semantic.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/TestDiscoveryService.cs` — Modify

**Why (rule 6):** `FindTestsAsync` moves to `code_symbol(includeTests)`; diagnostics stay for the
retained diagnostics tool.

**Done when:** `FindTestsAsync` is called only by `CodeSearchService` (or moved there), not exposed
as a tool; `GetDiagnosticsAsync` remains for Plan B.

### `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/SourceCodeAnalysisManifestTests.cs` — Modify

**Why (rule 6):** The manifest must assert the final 16-tool surface after Plan C and Plan A.

**Done when:** Assert 16 tools and 16 capabilities; assert all removed names are absent; assert
merged descriptions mention `includeSource`, `includeTests`, `includeDataFlow`, `baseRevision`, and
the trace include flags.

### `AGENTS.md`, `wiki/`, `Requirements/`, `docs/` — Modify

**Why (rule 1, 6):** The agent instructions must teach the merged surface.

**Done when:** Every removed name has a one-line replacement; examples use the new flags; no
documentation promises a tool that no longer exists.

## Ordered steps

1. Finalize the 16-name list and merged signatures.
2. Change tool names and delete merged MCP methods; add merged methods.
3. Change the capability interface and implementation.
4. Add the combined DTOs.
5. Wire `CodeSymbol`/`CodeSearchService` for key-or-position, source, and tests.
6. Wire `CallGraphService` for `includeDataFlow`.
7. Wire `ChangeImpactService` for symbol/diff mode.
8. Add `EndpointCatalogService`; wire `search_runtime_routes` and `trace_endpoint_execution`.
9. Remove `AuthorizationService`, `DependencyScanner`, and the old public test-discovery method
   after no references remain.
10. Update manifest tests and docs; build/test.
11. Record the merge gate in post-plan evidence.

**Completion condition:** 16/16 manifest; all 11 removed/merged names absent; merged tools return
the combined DTO shape; build 0 errors; tests compile and the manifest tests pass.

## Validation

```powershell
dotnet build AgentMcpHelper.slnx --nologo
dotnet test tests/AgentSession.MCP.SourceCodeAnalysis.Tests/AgentSession.MCP.SourceCodeAnalysis.Tests.csproj --nologo
```

Expected:

- Build 0 errors.
- Exactly 16 `[McpServerTool]` methods and 16 descriptor capabilities.
- `code_symbol` accepts both `symbolKey` and `file`+`line`; `includeSource`/`includeTests` are
  present.
- `get_method_call_graph` exposes `includeDataFlow`.
- `analyze_change_impact` exposes both `symbolKey` and `baseRevision`.
- `trace_endpoint_execution` exposes service/table/database/authorization flags.
- `search_runtime_routes` exposes controller/authorization/grouping filters.
- No removed tool name appears in code or docs.

## Open decisions

- Approve keeping `search_code_text` separate instead of merging it into `code_search`. Recommended:
  keep separate; it is the reliable fast path and has a different result shape.
- Approve removing `get_source_code` in favor of `code_symbol(includeSource:true)`. Recommended:
  remove; one symbol query should return its declaration and body when asked.

## References

- `KnowledgeBase/Plans/source-code-analysis-tool-removal.md` — Plan C (must run first).
- `KnowledgeBase/Plans/source-code-analysis-defect-fixes.md` — Plan B (must run after this).
- `KnowledgeBase/Plans/source-code-analysis-remediation.pre-plan-evidence.md` — shared rules and
  own-review findings.
- `KnowledgeBase/Plans/source-code-analysis-tool-merge.post-plan-evidence.md` — execution record.
- `KnowledgeBase/Plans/source-code-analysis-remediation.working-evidence.md` — merge rationale and
  rejected alternatives.
