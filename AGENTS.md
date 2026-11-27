# Agent instructions

## Code navigation and analysis: prefer the SourceCodeAnalysis MCP tools

When working in this repository (or any repository where the `source-code-analysis` MCP server
is pointed), use the SourceCodeAnalysis MCP tools for structural code questions instead of the
raw filesystem tools:

- Orient in the solution and check readiness → `get_solution_overview(includeReadiness: true)`.
- Find a class/interface/member by name across all projects → `code_search`.
- Read a file or a line range inside the solution → `get_file_content`.
- Search literal source text → `search_code_text` (globs supported in `fileFilter`).
- Resolve one symbol by key or `file` + `line` → `code_symbol`; set `includeSource` and
  `includeTests` when needed.
- Expand call relationships and bounded data flow → `get_method_call_graph`.
- Inspect runtime routes, authorization, and controller grouping → `search_runtime_routes`.
- Trace one endpoint vertically → `trace_endpoint_execution`.
- Inspect DI, EF contexts, database operations, configuration, and exceptions with
  `get_service_registrations`, `resolve_service_implementation`, `get_dbcontext_model`,
  `find_database_operations`, `find_configuration_usage`, and `trace_exception_flow`.
- Analyze a symbol or local diff → `analyze_change_impact`.
- Diagnose why semantic tools are degraded → `get_compilation_diagnostics`.

Every result carries `status` and `confidence`. If `status` is `degraded`, `not-found`, or
`unavailable`, read `warnings` before treating an empty result as absence. Use `projectFilter`
where available for large solutions; it scopes compilation and readiness to the project you need.

Use the generic tools (`Glob`, `Grep`, `Read`) only for non-code files or when the target is
outside the loaded solution root.

The server analyzes `TargetApp__SolutionRoot` when it is set, and falls back to the current
working directory when it is unset, so it should cover the repository the agent is operating in.
