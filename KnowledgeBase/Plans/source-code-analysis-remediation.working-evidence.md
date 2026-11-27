# Working evidence — source_code_analysis remediation

## Surface decision

### Rejected: keep 27 tools and fix each

Reason: the report and live probes show duplicate capabilities, and several tools are names for the same
question (`code_symbol_at`, `find_tests_for_symbol`; `trace_endpoint_to_services/tables`,
`trace_endpoint_execution`; `get_changed_symbols`, `analyze_diff_impact`,
`analyze_change_impact`). Keeping 27 preserves the negative agent experience: too many choices,
inconsistent shapes, and false confidence.

### Chosen: 16 tools

Removed/merged 11 tools:

- `code_symbol_at` → `code_symbol` accepts `symbolKey` or `file` + `line`.
- `find_tests_for_symbol` → `code_symbol(includeTests: true)`.
- `get_source_code` → `code_symbol(includeSource: true)`.
- `get_changed_symbols` + `analyze_diff_impact` → `analyze_change_impact` accepts
  `symbolKey` or `baseRevision` and returns changed symbols.
- `trace_method_data_flow` → `get_method_call_graph(includeDataFlow: true)`.
- `trace_endpoint_to_services` + `trace_endpoint_to_tables` → `trace_endpoint_execution`
  with `includeServices`, `includeTables`, `includeDatabase`.
- `get_endpoint_authorization` + `search_controller_actions` → `search_runtime_routes`
  returns authorization and controller grouping.
- `get_controller_dependency_graph` → removed; no accurate information and covered by endpoint trace.

Kept `search_code_text` as a separate tool because it is a robust Tier-0 source scan with a
different result shape and cost profile from semantic symbol search. This differs from the report,
which merged text search into `code_search` and omitted `get_source_code`; it keeps the surface at
16 while preserving the two genuinely different search questions.

## Reference resolution decision

### Rejected: add `MSBuildWorkspace` immediately

Reasons: new package/restore dependency, design-time build may write to `obj`, single-file publish
risk, and the host must remain usable where only the .NET SDK/runtime is present. Keep it as a
deferred fallback if the offline resolver misses a real project shape.

### Chosen: offline per-project resolver

- Parse csproj with `XDocument` (not substring search).
- Resolve per-target reference packs from `dotnet/packs/<Framework>.Ref/<version>/ref/<tfm>`.
- Resolve NuGet compile assets from `obj/project.assets.json`; fall back to the global package
  cache and `Directory.Packages.props` when assets are missing.
- Synthesize SDK implicit/global usings when `ImplicitUsings` is enabled; include explicit
  `<Using Include="..." />` items.
- Include generated global-usings files when present; do not include all of `obj` (that would
  duplicate assembly info and generated code).
- Filter metadata references through `PEReader.HasMetadata`; de-duplicate by assembly simple name.
- Never add host `AppDomain` assemblies unless no reference pack is available; surface a warning
  when that fallback is used.

## Surface impact

`AGENTS.md`, `Requirements/Roslyn_MCP_Implementation_Requirements.md`, wiki pages, manifest tests,
and the module descriptor all currently assume 27 tools. They must move together. The plan keeps a
migration table so an agent using an old name gets a clear "tool removed; use X" message in
documentation, not a silent failure.

## Deferred decisions

- Whether to add `Microsoft.CodeAnalysis.Workspaces.MSBuild` later. Decision gate: if the offline
  resolver cannot reach zero infrastructure diagnostics on `C:\Git\MIDALoans`, add the MSBuild
  workspace behind a configuration flag rather than replacing the offline path.
- Whether to expose `get_source_code` again. Decision gate: if `code_symbol(includeSource: true)`
  produces responses too large for agents, restore `get_source_code` with line-range parameters
  and remove another low-value tool.
- Whether to keep `search_code_text` separate. Decision gate: if agents repeatedly call both text
  and symbol search for the same query, revisit a `code_search(mode)` union.
