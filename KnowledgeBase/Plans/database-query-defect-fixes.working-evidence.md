# Plan B — Working evidence

Plan: `KnowledgeBase/Plans/database-query-defect-fixes.md`
Purpose: revision history and design decisions. Read only when reviewing why the
plan changed.

## Revision history

| Version | Date | Change |
|---|---|---|
| 1 | 2026-11-06 | Initial defect-fix plan for the 10-tool surface. |
| 2 | 2026-11-06 | Scoped to the SQL-only surface after DAB tools were removed. |
| 3 | 2026-11-06 | Rewritten for the post-Plan-A code; added the exact IN-list rewrite algorithm, error-code mapping, confidence policy, and review evidence. |

## Decisions

- **Row-cap enforcement:** read at most `rowCap` rows, peek one extra row to
  detect overflow, set `Truncated=true`, and map it to the envelope's
  `truncated` flag.
- **IN-list syntax:** replace `@ids` with `@ids_0, @ids_1` (no extra
  parentheses) because the documented SQL shape is `IN (@ids)`.
- **IN-list scanning:** a dedicated SQL scanner copies string, double-quoted,
  bracket, line-comment, and block-comment regions verbatim; only bare
  `@identifier` tokens outside those regions are replaced.
- **List detection:** `JsonElement` array or non-string/non-byte
  `IEnumerable`; reject empty lists and nested arrays/objects.
- **Error taxonomy:** add `invalid_statement`, `forbidden_by_policy`, and
  `object_not_found`; keep existing codes. `SqlSafetyException` carries the
  code.
- **SQL error mapping:** 207/208/4104 → `object_not_found`; 4145 →
  `invalid_filter`; 245/8114/8115 → `query_failed`; -2 → timeout; -1 →
  unavailable.
- **Confidence:** add an optional `confidence` parameter to `ToolResult.Fail`
  with the current `"high"` default. DatabaseQuery failures pass `"medium"` for
  validation/policy and `"low"` for transport/unknown.
- **Docs:** add the list-expansion and row-cap behavior to the
  `query_table_records` description (the examples tool no longer exists).

## Rejected alternatives

| Alternative | Why rejected |
|---|---|
| Inject `TOP (rowCap)` into the caller SQL | Rewriting caller SQL is riskier than stopping the reader; it also breaks aggregates. |
| Replace `@ids` with `(@ids_0, @ids_1)` | Produces `IN ((...))` for the documented `IN (@ids)` shape. |
| Use `string.Replace` for placeholders | Would rewrite placeholders inside literals/comments. |
| Change `ToolResult.Fail` default to `"low"` | Alters every module; the plan only needs DatabaseQuery failures to change. |
| Map 207 (invalid column) to `object_not_found` | Accepted: it is a missing-object class for consumers, matching the plan/recommendation. |
| Add a new DB round-trip test for row cap | No DB fixture in unit tests; use live smoke instead. |
