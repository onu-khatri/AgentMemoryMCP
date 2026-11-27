# aspnet_intel MCP — Re-test (r2) — Findings

- **Server:** `aspnet-intelligence-mcp` v1.0.0 (17 tools)
- **Previous run:** `../aspnet_intel-2026-11-05/findings.md` (35 tools)
- **Re-test date:** 2026-11-06
- **Evidence:** `./requests-responses.md`

## Executive summary

**The consolidation was implemented almost exactly as recommended: 35 → 17 tools.** The four duplicate schema readers became two, four snapshot tools became one, three endpoint lookups became one, three HTTP tools became one, three report generators became one, and the two cache tools merged. Four tools were removed (`get_live_schema_fingerprint`, `search_snapshot_tables`, `get_ef_entity_details`, `detect_pending_model_changes`).

More importantly, the **data defects were fixed, not just the surface**:

| Previously broken | Now |
|---|---|
| `get_snapshot_table_schema` emitted a duplicate `Id` on every table | One `Id`; `B_Loan` = 24 columns (matches `sys.columns`) |
| Every FK had `principalTable:"<unresolved>"`, `principalColumns:[]` | Resolved: `profiling.S_Area`, `core.S_Customer`, `loan.S_RateType`, `loan_workflow.*` with `principalColumns:["Id"]` |
| `primaryKey` property missing on keyless tables | Present as `{"columns":[]}` |
| `list_pending_migrations` listed `LibDbContextModelSnapshot` | Only the real pending migration; snapshot excluded |
| `compare_schema_sources` flagged 100 % of columns | `[]` for `B_Loan` (false positives gone) |
| `diff_openapi_runtime_routes` emitted `[controller]` templates | Real controller names substituted |
| `get_openapi_schema` unresolvable | Returns a component-name list **and** the resolved schema |
| `refresh_discovery_catalog` returned only a timestamp | Returns `invalidated:1` + fingerprints including **openapi** |
| `build_api_request_preview` leaked the internal base URL | `execute_api` reports `baseUrlConfigured:true` only |
| `confidence:"high"` on everything | Errors/unavailable now `low`/`medium`; `list_dbcontexts` downgraded to `medium` |

**Verdict split: 13 works · 2 partial · 2 unavailable-but-correct = 17.**

## What is still wrong

### 1. `diff_openapi_runtime_routes` — correct but unusable at scale (partial)

`[controller]` substitution is fixed, but the tool now returns **several thousand** entries, every one `kind:"undocumented_endpoint"` and `severity:"review"`. Roughly 100 generic CRUD controllers × 3 routes each dominate the output, burying the handful of genuinely interesting findings (`Internals/Cache/*`, `MaintenanceModule/*`).

There is no `limit`, `severity` filter, or pagination parameter, and no `stale_documented_endpoint` entries were observed (still one-directional). `confidence` correctly dropped to `medium`.

**Fix:** add `severity` scoring (e.g. generic CRUD = `info`, hand-written controllers = `review`), a `limit`/`cursor`, and dedupe by controller template.

### 2. `compare_schema_sources` — false positives fixed, detection unverified (partial)

`B_Loan` now returns `[]` at `confidence:"medium"`. That is consistent with a fixed normalizer (`int`/`int(4)`, `bit`/`bit(1)`, `rowversion`/`timestamp(8)` no longer compared as strings). However **no positive case could be constructed**, so I cannot confirm the tool still *detects* real drift rather than simply returning silence. An empty result with `confidence:"medium"` and no explanation is indistinguishable from "the comparison did not run".

**Fix:** report what was compared (`tableCount`, `columnCount`, `sources`) alongside the diff, so an empty result is provably a clean comparison.

### 3. `execute_api` dryRun is thin (minor)

It returns `mode:"preview"`, `method`, `route`, `baseUrlConfigured:true` — but not the resolved URL, headers, or body it would send. That is safer than leaking the host, but less useful than the old preview. `baseUrlConfigured:false` is also untested (the environment is configured).

### 4. Cross-server inconsistency

`database_query.get_database_info` reports `pendingDetectionAvailable:false` while `aspnet_intel.list_migrations` reports `pendingDetectionAvailable:true` for the same database. Both are honest about their own capability, but a consumer reading both sees a contradiction.

## Tool-by-tool verdict

| Tool | Verdict | Evidence |
|---|---|---|
| `get_server_info` | **WORKS** | Correctly merges capabilities + environment + security policy. |
| `get_snapshot_info` | **WORKS** | Merges status/summary/fingerprint/model list; fingerprint `sha256:839d45be42369842`, 698 tables, 10 432 columns. |
| `get_snapshot_table_schema` | **WORKS (fixed)** | Single `Id`, resolved FK principals, `primaryKey` present on keyless tables. |
| `search_ef_entities` | **WORKS** | Correct paging/entity mapping; corrected shape. |
| `list_migrations` | **WORKS (fixed)** | `state:"pending"` → exactly 1 real migration; snapshot excluded; `totalCount`/paging. |
| `search_api_endpoints` | **WORKS** | Correct payload; now exposes `schemaName`, which enables schema resolution. |
| `get_openapi_schema` | **WORKS (fixed)** | Returns ~430 component names + resolved `GetAllLoansUseCaseResponseDto_0`. |
| `get_server_info`-adjacent `list_dbcontexts` | **WORKS** | 3 contexts; confidence correctly downgraded to `medium`. |
| `list_openapi_documents` | **WORKS** | 3 documents, stable. |
| `refresh_discovery_catalog` | **WORKS (fixed)** | `invalidated:1`; fingerprints for `ef-snapshot`, `openapi`, `runtime-routes`. |
| `execute_api` | **WORKS (minor gap)** | dryRun works, no base-URL leak; preview payload is thin. |
| `generate_report` | **WORKS** | `kind:"bug"` renders correct Markdown. |
| `validate_response_status` | **WORKS** | `201` vs `200` → `passed:false`. |
| `compare_schema_sources` | **PARTIAL** | False positives gone; detection unverified. |
| `diff_openapi_runtime_routes` | **PARTIAL** | Templates fixed; thousands of `severity:"review"` entries, no paging. |
| `docker_ps` | **UNAVAILABLE (correct)** | `source_unavailable`, `confidence:"low"`. |
| `docker_logs` | **UNAVAILABLE (correct)** | Same, with remediation hint. |

## Confirmed-fixed inventory

1. Duplicate `Id` column — **fixed** (24 columns; verified against `sys.columns` in the baseline run).
2. `<unresolved>` FK principal table/columns — **fixed**.
3. `primaryKey` absent on keyless tables — **fixed** (`{"columns":[]}`).
4. Snapshot class listed as a migration — **fixed**.
5. Type-comparison false positives — **fixed** (detection unverified).
6. `[controller]` route templates — **fixed**.
7. OpenAPI schema names undiscoverable — **fixed**.
8. `openapi` missing from the fingerprint store — **fixed**.
9. Internal base URL disclosed in preview — **fixed**.
10. `confidence:"high"` on errors — **fixed** for `source_unavailable` (`low`) and drift (`medium`).

## Remaining recommendations

| Priority | Item |
|---|---|
| **P1** | `diff_openapi_runtime_routes`: severity scoring + `limit`/pagination + template dedupe. As-is the output cannot be triaged. |
| **P2** | `compare_schema_sources`: include comparison metadata (`sources`, `tablesCompared`, `columnsCompared`) so an empty diff is self-evidencing. |
| **P2** | `execute_api` preview: return the fully resolved URL and header names (not the host), and test the unconfigured path. |
| **P3** | Align `pendingDetectionAvailable` semantics between `aspnet_intel` and `database_query`. |
| **P3** | `get_snapshot_info` column total moved 10 025 → 10 432; document that a snapshot regeneration changes the fingerprint (expected, but it invalidates cached consumer assumptions). |

## Regression check

No regressions found. Every tool that worked in the baseline still works, and the absorbed capabilities are reachable through the consolidated tools. The only capability no longer present is the standalone `get_live_schema_fingerprint` — correct, since it never measured anything live.
