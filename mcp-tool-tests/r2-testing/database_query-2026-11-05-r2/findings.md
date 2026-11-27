# database_query MCP — Re-test (r2) — Findings

- **Server:** `database_query` (3 tools)
- **Previous run:** `../database_query-2026-11-05/findings.md` (10 tools)
- **Re-test date:** 2026-11-06
- **Evidence:** `./requests-responses.md`

## Executive summary

**10 → 3 tools. Both functional bugs are fixed, and the error taxonomy was corrected.**

| Previously broken | Now |
|---|---|
| `rowCap:100` advertised but unenforced (467 and 150 rows returned) | **Enforced**: `TOP (150)` returned exactly 100 rows with `rowCap:100` **and** `truncated:true` |
| `IN (@ids)` bound `[3,4]` as one string → SQL 245 | **Works**: array expanded, both rows returned |
| `execute_sql` routed SQL to a DAB REST path (`Invalid Entity path: query`) | Tool removed |
| `query_table_records_examples` promised IN-list support that did not exist | Tool removed (static docs no longer outlive the code) |
| `invalid_filter` used for missing table, multi-statement and policy rejection | `invalid_statement` / `forbidden_by_policy` |
| `confidence:"high"` on errors | Errors now `confidence:"medium"` |
| `get_migrations_history_status` returned only `reachable:true` | `get_database_info` returns `appliedMigrationCount:205` and `latestAppliedMigrationId` |
| 205 migration ids in one unpaged array | `list_migrations` supports `state`/`offset`/`limit`/`totalCount` |
| DAB payloads double-encoded as escaped strings | No longer applicable — the DAB tools were removed |

**Verdict: 3 of 3 tools work.**

## What changed beyond the recommendation (needs confirmation)

`read_entities` and `execute_graphql` were **also removed**. My recommendation kept them (5 tools). The server now offers SQL only.

- If nothing consumed the DAB REST/GraphQL surface, this is a correct simplification.
- If anything did, this is a **capability regression**: there is no longer any way to read an entity by key or to run a GraphQL query.

**Action:** confirm this was intentional. If it was not, restore `read_entities` (absorbing `read_entity`, returning a single object with `$select`) and `execute_graphql` (returning a parsed object, not `data.json`).

## Tool-by-tool verdict

| Tool | Verdict | Evidence |
|---|---|---|
| `get_database_info` | **WORKS** | Identity + reachability + `appliedMigrationCount:205` + `latestAppliedMigrationId`; `pendingDetectionAvailable:false` (honest — only applied state is known). |
| `list_migrations` | **WORKS** | `state`, `offset`, `limit`, `totalCount`, `items`, `appliedCount`, `latestAppliedMigrationId`. |
| `query_table_records` | **WORKS** | Row cap enforced + `truncated` signalled; IN-list expansion works; guards intact; error codes corrected. |

## Remaining issues

### 1. `pendingDetectionAvailable:false` (informational)

Both `get_database_info` and `list_migrations` report `pendingDetectionAvailable:false`. This is honest — the server only reads `__EFMigrationsHistory` and does not compile migrations. But `aspnet_intel.list_migrations` reports `pendingDetectionAvailable:true` for the same database, so the two servers disagree in a way a consumer will notice. Worth aligning the wording or the semantics.

### 2. Cap behaviour requires caller-side paging (by design)

`TOP (500)` now returns 100 rows with `truncated:true`. Correct, but consumers must loop. Consider accepting an explicit `maxRows` (up to a safe ceiling) so a deliberate larger read does not require N round-trips.

### 3. No schema/table discovery tool

With `execute_sql` gone and only `query_table_records` remaining, discovering available tables requires querying `sys.tables`/`INFORMATION_SCHEMA` through `query_table_records` — which works but is undocumented. Consider mentioning it in the tool description.

## Regression check

No regressions in the remaining tools. The two functional bugs (`rowCap`, IN-list) that were the core of the previous report are both resolved, and both were re-verified with the same probes that previously failed.
