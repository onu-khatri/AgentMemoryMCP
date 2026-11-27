# Post-plan evidence — source_code_analysis tool merge (Plan A)

Status: **executed 2026-11-06**.

## Gate A1 — 16-tool surface

- [x] `SourceCodeAnalysisTools` reflection reports exactly 16 `[McpServerTool]` methods.
- [x] Descriptor reports exactly 16 capabilities.
- [x] These merged names are absent: `code_symbol_at`, `get_source_code`,
      `trace_method_data_flow`, `get_changed_symbols`, `analyze_diff_impact`,
      `trace_endpoint_to_services`, `trace_endpoint_to_tables`, `search_controller_actions`.
- [x] `search_code_text` remains separate and documented as the Tier-0 fast path.
- [x] All 11 removed/merged names from Plans C + A have a documented replacement.
- [x] Build: `dotnet build AgentMcpHelper.slnx --nologo` → 0 errors.
- [x] SourceCodeAnalysis tests: **178 passed / 0 failed** (final Plan B run).
- [x] Module line coverage: **90.2%** (`AgentSession.MCP.SourceCodeAnalysis`).

## Gate A2 — merged behavior

- [x] `code_symbol` accepts `symbolKey` or `file` + `line`; `includeSource`/`includeTests` work.
- [x] `get_method_call_graph` exposes `includeDataFlow`, direction, and interface flag.
- [x] `analyze_change_impact` accepts `symbolKey` or `baseRevision` and returns changed symbols.
- [x] `trace_endpoint_execution` accepts route or controller/action and include flags.
- [x] `search_runtime_routes` returns authorization metadata and controller grouping.
- [x] `get_compilation_diagnostics` is paged and separates infrastructure from user diagnostics.

## Notes

- Plan A changed the surface and combined DTO shapes; semantic correctness is evidenced in Plan B.
- Live checks after Plan B: `code_search("LoanModuleFunctionalities")` → 2 hits;
  `search_code_text("DbContext", "*.cs")` → 5 hits; `resolve_service_implementation("ILinkService")`
  → `LinkService`; `get_dbcontext_model()` → 6 contexts.
