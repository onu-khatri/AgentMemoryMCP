---
kind: implementation-plan-index
status: Implemented
scope: batch
change: source-code-analysis-remediation
task: source_code_analysis-remediation
created_at: 2026-11-06
plan_version: 2
approved_by: user
approved_at: 2026-11-06
implemented_at: 2026-11-06
---

# `source_code_analysis` remediation — plan set

This is the index for the three implementation plans. The original combined plan is superseded by
the split below, matching the `aspnet_intel` plan-set pattern.

## Sequence

1. **Plan C — Removal (27 → 24):**
   `KnowledgeBase/Plans/source-code-analysis-tool-removal.md`
   Removes `get_controller_dependency_graph`, `get_endpoint_authorization`, and
   `find_tests_for_symbol`.
2. **Plan A — Merge (24 → 16):**
   `KnowledgeBase/Plans/source-code-analysis-tool-merge.md`
   Merges `code_symbol_at`, `get_source_code`, `trace_method_data_flow`,
   `get_changed_symbols`, `analyze_diff_impact`, `trace_endpoint_to_services`,
   `trace_endpoint_to_tables`, and `search_controller_actions` into the kept tools.
3. **Plan B — Defect fixes (16-tool surface):**
   `KnowledgeBase/Plans/source-code-analysis-defect-fixes.md`
   Fixes reference resolution, implicit usings, readiness/status, symbol resolution, search,
   graph/impact/Git, ASP.NET/EF, diagnostics, configuration, and exception flow.

## Final 16 tools

1. `get_solution_overview`
2. `get_file_content`
3. `code_search`
4. `code_symbol`
5. `search_code_text`
6. `get_method_call_graph`
7. `search_runtime_routes`
8. `trace_endpoint_execution`
9. `get_service_registrations`
10. `resolve_service_implementation`
11. `get_dbcontext_model`
12. `find_database_operations`
13. `analyze_change_impact`
14. `get_compilation_diagnostics`
15. `trace_exception_flow`
16. `find_configuration_usage`

## Gates

- **Gate C:** 24 tools; removed names absent; build/tests pass.
- **Gate A:** 16 tools; merged signatures and combined DTOs work.
- **Gate B:** semantic probes on `C:\Git\MIDALoans` pass; no false empty high-confidence results;
  all 16 tools have live evidence.
- **Gate D:** full build/tests, live smoke matrix, and docs updated.

## Shared evidence

- `source-code-analysis-remediation.pre-plan-evidence.md` — rules, reconnaissance, own probe, and
  own-review findings. Read before any plan.
- `source-code-analysis-remediation.working-evidence.md` — surface/resolver rationale and rejected
  alternatives.
- Plan-specific post-plan evidence:
  - `source-code-analysis-tool-removal.post-plan-evidence.md`
  - `source-code-analysis-tool-merge.post-plan-evidence.md`
  - `source-code-analysis-defect-fixes.post-plan-evidence.md`

## Open decisions

1. Approve the 16-tool target and the 11 removed/merged names.
2. Approve the offline reference resolver; use `MSBuildWorkspace` only if Gate B cannot reach zero
   infrastructure diagnostics.
3. Approve untracked files by default in `analyze_change_impact`.

## References

- `KnowledgeBase/Plans/source-code-analysis-tool-removal.md`
- `KnowledgeBase/Plans/source-code-analysis-tool-merge.md`
- `KnowledgeBase/Plans/source-code-analysis-defect-fixes.md`
- `KnowledgeBase/Plans/source-code-analysis-remediation.pre-plan-evidence.md`
- `KnowledgeBase/Plans/source-code-analysis-remediation.working-evidence.md`
