# aspnet_intel MCP — Findings

- **Server:** `aspnet-intelligence-mcp` v1.0.0 (35 tools; modules `openapi`, `runtime-routes`, `ef-snapshot`, `migrations`, `drift`, `api-testing`)
- **Solution:** `C:\Git\MIDALoans`; database `MIDA_loans_2026-09-17`
- **Date:** 2026-11-05
- **Evidence:** `.tmp/mcp-tool-tests/aspnet_intel-2026-11-05/requests-responses.md`

## Executive summary

**22 of 35 tools are reliable. 4 are partial, 2 fail correctly, 4 produce wrong answers, 2 contain data bugs, 1 is unusable.**

This server is in far better shape than `source_code_analysis`: nothing is silently empty, the environment is genuinely wired up (app, Swagger and SQL all reachable; a live HTTP call returned a real 403), and the two Docker tools fail with an accurate, actionable configuration message. `detect_pending_model_changes` is a model of how a degraded capability should report itself.

The damage is concentrated in **drift** and **schema provenance**:

- `compare_schema_sources` declares **100 % of the columns of `B_Loan` drifted** because it compares EF store-type strings against raw SQL Server catalog representations (`int` vs `int(4)`, `bit` vs `bit(1)`, `rowversion` vs `timestamp(8)`).
- `diff_openapi_runtime_routes` reports every generic base-controller **route template** (`GET /restricted/LoanModule/[controller]/{id}`) as a concrete undocumented endpoint.
- `get_ef_entity_details` and `get_live_schema_fingerprint` return snapshot data under names that assert something else.
- `list_pending_migrations` counts `LibDbContextModelSnapshot` as a pending migration.
- `get_openapi_schema` cannot be used at all: no tool lists component names and endpoint payloads are inlined without `$ref`.

One shared root defect drives the schema noise: **the snapshot model emits a duplicate `Id` column for every table** (one `storeType:"int"`, `generation:"identity"`; one `storeType:"unknown"`, `generation:"none"`) and **cannot resolve any foreign-key principal** (`principalTable:"<unresolved>"`, `principalColumns:[]`). This inflates column counts, corrupts comparisons, and makes the FK data useless for join reasoning.

## Primary defect: duplicated columns + unresolved FK principals

Every table inspected (`loan.B_Loan`, `loan.B_Loan_Log`, `loan.BR_Assignment_Loan`, `loan.BR_Assignment_Loan_Log`, `loan.BR_Loan_Person`) shows the same pattern:

```json
{"storeColumnName":"Id","mappedPropertyNames":["Id"],"clrType":"int","storeType":"int","nullable":true,"generation":"identity","concurrencyToken":false},
{"storeColumnName":"Id","mappedPropertyNames":["Id"],"clrType":"int","storeType":"unknown","nullable":true,"generation":"none","concurrencyToken":false}
```

```json
{"name":"FK_CustomerId","columns":["CustomerId"],"principalSchema":"dbo","principalTable":"<unresolved>","principalColumns":[],"deleteBehavior":"Restrict"}
```

Effects:
- `loan.B_Loan` is reported with **25 columns**; the real shape is 24 (the duplicate `Id` is emitted twice).
- `get_snapshot_summary` totals (10 025 columns / 1 279 FKs across 698 tables) are therefore inflated wherever a table has an identity `Id` — **but not universally**. Re-verified: `loan.B_Loan` reports 25 columns against 24 real (`sys.columns`), while `dbo.ScriptData` reports a single column with no duplicate. The exact total inflation is therefore **≤ 698 and has not been measured**; treat 10 025 as an upper bound, not as "698 phantom columns".
- Every FK loses its target table and target column, so the schema cannot answer "what does `CustomerId` point at?" — the single most common reason to read an FK.

Likely cause: a shadow/identity property and the explicit `Id` mapping are both projected, and the principal side is not being resolved from the snapshot's relationship metadata.

## Tool-by-tool verdict

Legend: **WORKS** · **PARTIAL** · **WRONG** = confident but false · **BUG** = exception in an otherwise working tool · **UNAVAILABLE** = fails correctly · **UNUSABLE**

| Tool | Verdict | Evidence |
|---|---|---|
| `get_mcp_capabilities` | **WORKS** | Correct name/version/module list. |
| `get_agent_environment_warnings` | **WORKS** | All four flags true; corroborated by a real HTTP 403. |
| `get_security_policy_summary` | **WORKS** | `deleteForbidden:true` matches the observed DELETE rejection. |
| `get_snapshot_status` | **WORKS** | `LibDbContextModelSnapshot` / `MigrationsManager` / `LibDbContext` / `sha256:7ccb039a01aaa81d`. |
| `get_snapshot_summary` | **WORKS** (inflated) | 49/698/10 025/1 279/1 557 — counts include the phantom `Id` columns. |
| `get_snapshot_fingerprint` | **WORKS** | Stable hash. |
| `get_live_schema_fingerprint` | **WRONG** | Returns the snapshot hash and `source:"ef-migration-snapshot"`; no live measurement is made. Name asserts otherwise. |
| `list_model_snapshots` | **WORKS** | Single snapshot, consistent with `get_snapshot_status`. |
| `list_dbcontexts` | **WORKS** | Distinguishes `LibDbContext` (snapshot owner) from `AppDbContext` / `HighPrivilegeDbContext` (registered, source-derived). |
| `detect_pending_model_changes` | **WORKS** | Explicit `status:"unavailable"` + reason + alternative. Best-in-class degraded behaviour. |
| `list_migrations` | **BUG** | Emits `LibDbContextModelSnapshot` as a migration (`hasDesignerModel:false`) alongside 205 real migrations. |
| `list_pending_migrations` | **BUG** | `["20261104165535_us-116152-1_1","LibDbContextModelSnapshot"]` — the second element is not a migration. (Cross-checked: the first element *is* genuinely absent from `__EFMigrationsHistory`.) |
| `search_ef_entities` | **WORKS** | Correct schema/table/entity-type mapping and paging. |
| `search_snapshot_tables` | **WORKS** | Byte-identical to `search_ef_entities` for the same filter. |
| `get_snapshot_table_schema` | **PARTIAL** | Correct structure, but carries the duplicate-`Id` and `<unresolved>`-FK defects. |
| `get_ef_entity_details` | **WRONG** | Returns the **migration snapshot**, not the compiled EF model; differs from `get_snapshot_table_schema` only in the `source` label. |
| `compare_schema_sources` | **WRONG** | 25/25 columns of `B_Loan` flagged `type_mismatch`, including `int`→`int(4)`, `bit`→`bit(1)`, `rowversion`→`timestamp(8)`. No `missing_table`/`extra_table`/`missing_column`/`nullability_mismatch`/`key_mismatch` at all, which is implausible for a snapshot whose applied migrations stop 12 days before the DB. |
| `diff_openapi_runtime_routes` | **WRONG** | Reports `[controller]` route *templates* (e.g. `GET /restricted/LoanModule/[controller]/{id}`) as concrete undocumented endpoints; only `undocumented_endpoint` kind observed, so drift is one-directional; every entry is `severity:"review"`. |
| `list_openapi_documents` | **WORKS** | Three documents, stable across invalidate/refresh. |
| `search_api_endpoints` | **WORKS** | Rich, correct payload (route, params, required flags, response codes). |
| `get_api_endpoint_details` | **WORKS** | Same object as `search_api_endpoints`. |
| `resolve_endpoint_pattern` | **WORKS** | `GET */GetAllLoans` resolves to the single real route. |
| `get_openapi_schema` | **UNUSABLE** | `not_found` for `Loan`, `ProblemDetails`, `GetAllLoansResponse`, `LoanResponse`; no tool lists component names and responses are inlined (`schemaType:"object"`, no `$ref`). |
| `generate_schema_inventory_report` | **WORKS** | Full 698-table Markdown table; internally consistent with the summary (and inherits the inflated column counts). |
| `generate_endpoint_test_scenarios` | **WORKS** | Four scenario descriptions. Weak: no concrete values, no expected statuses, and a "boundary values on numeric/date parameters" line for a method with no numeric/date parameter. |
| `validate_response_status` | **WORKS** | `201` vs `200` → `passed:false` with message. |
| `build_api_request_preview` | **WORKS** | Relative route accepted with query preserved; absolute URL rejected. Error code `invalid_filter` is misnamed. |
| `generate_bug_report` | **WORKS** | Correct Markdown table; `severity` is passed through unvalidated. |
| `invalidate_metadata_cache` | **PARTIAL** | Returns `{"namespace":"openapi"}` only — no count, no indication anything was cached. Indistinguishable from a no-op. Module still worked afterwards. |
| `refresh_discovery_catalog` | **PARTIAL** | Returns `{"scope":"openapi","refreshedAtUtc":...}`; afterwards `get_discovery_fingerprints` still has **no `openapi` entry**. |
| `get_discovery_fingerprints` | **PARTIAL** | Lazy store: `count:0` early, `count:2` later. Only `ef-snapshot` and `runtime-routes` are ever fingerprinted — never `openapi`, `migrations` or `sql-live`. |
| `docker_ps` | **UNAVAILABLE** | `source_unavailable: Docker:ComposeProjectPath is not configured.` Correct. |
| `docker_logs` | **UNAVAILABLE** | Same, with remediation hint (`Set it on the aspnet_intel environment`). Correct. |
| `execute_api_readonly` | **WORKS** | Real 403 from the app; empty body (no PII). Does not report elapsed time or response headers. |
| `execute_api_mutation` | **WORKS** (guard) | `DELETE` rejected **before** dispatch: `not_authorized: DELETE is forbidden by the mutation policy.` Correct safety behaviour; error code is misnamed. |

## Cross-cutting defects

1. **`confidence:"high"` is unconditional.** Every response carries it — successful reads, `source_unavailable`, `not_found`, and policy rejections alike. The field therefore carries no information and should be reserved for verified results (or replaced by an explicit `status`).
2. **Four tools, one implementation.** `search_ef_entities`, `search_snapshot_tables`, `get_snapshot_table_schema` and `get_ef_entity_details` return the same `B_Loan` payload. The distinction between "EF entity", "snapshot table" and "search" is nominal only.
3. **Type comparison is string comparison.** No normalization of `int`/`int(4)`, `bit`/`bit(1)`, `rowversion`/`timestamp(8)`, `datetime2` default scale, or decimal precision/scale. This is the single highest-value fix for the drift module.
4. **Route templates treated as routes.** `[controller]` is never substituted or excluded in `diff_openapi_runtime_routes`, producing hundreds of unreachable "endpoints".
5. **Schema-name discovery is impossible.** `get_openapi_schema` has no companion `list_schemas`, and the documents inline their response schemas, so there is no path from an endpoint to a valid component name.
6. **Misnamed error codes.** `invalid_filter` for a route-shape violation; `not_authorized` for a policy rejection that never reached the network. Consumers cannot branch correctly on these.
7. **Migration list is polluted by the snapshot class**, which then propagates into "pending migrations".
8. **Environment disclosure.** `build_api_request_preview` returns the internal base URL `https://presentation.local-dev.gmolapps.lcl:8443`. Not a secret, but it is infrastructure detail returned in a "preview" payload.

## Recommendations (priority order)

1. **Fix the snapshot projection**: drop the shadow `Id` duplicate and resolve FK principal table/columns from relationship metadata. This corrects column/FK totals, `get_snapshot_table_schema`, the four duplicated tools and the inventory report in one change.
2. **Normalize types in `compare_schema_sources`** before comparing: map catalog representations to canonical store types, ignore `rowversion`/`timestamp` aliasing, and only then compare precision/scale. Add `severity:"info"` for representational differences.
3. **Exclude the snapshot class** from `list_migrations` and therefore from `list_pending_migrations`.
4. **Substitute or filter `[controller]`** in `diff_openapi_runtime_routes`, and implement the `stale_documented_endpoint` direction so drift is bidirectional.
5. **Make `confidence` meaningful**, or add a `status` field (`ok` / `unavailable` / `not_found` / `rejected`) so `high` cannot sit on top of an error.
6. **Add `list_openapi_schemas`** (or emit `$ref` names in `search_api_endpoints`) so `get_openapi_schema` is reachable.
7. **Rename `get_ef_entity_details`** to what it does, or make it read the compiled model; **rename `get_live_schema_fingerprint`** or implement a real `sys.*` catalog hash.
8. **Report cache effects** from `invalidate_metadata_cache` / `refresh_discovery_catalog` (entries invalidated, fingerprint written) and fingerprint the `openapi` source.
9. **Fix error codes** (`invalid_route`, `forbidden_by_policy`).

## Practical guidance until fixed

Safe to rely on: capabilities/environment/security, all snapshot **reads** (with the column/FK caveats), `list_dbcontexts`, `detect_pending_model_changes`, all OpenAPI **search/details/resolve**, all pure-computation tools, `execute_api_readonly`, and the `execute_api_mutation` guard.

Treat with caution: `compare_schema_sources` (expect near-100 % false positives), `diff_openapi_runtime_routes` (template noise), `get_discovery_fingerprints` (incomplete coverage), `list_pending_migrations` (strip the snapshot entry).

Do not use: `get_openapi_schema` (no discoverable names), `get_ef_entity_details` / `get_live_schema_fingerprint` (snapshot surrogates), `docker_*` (unconfigured in this environment).

---

# Verification log (re-checked 2026-11-05)

| Claim as originally written | Re-check performed | Outcome |
|---|---|---|
| Verdict split "22 works / 4 partial / 2 unavailable / 4 wrong / 2 bugs / 1 unusable" | Enumerated the verdict table row by row | **CONFIRMED** — 22+4+2+4+2+1 = 35. |
| `loan.B_Loan` is reported with 25 columns while its real shape is 24 | `SELECT COUNT_BIG(*) FROM sys.columns WHERE object_id = OBJECT_ID('loan.B_Loan')` | **CONFIRMED → 24.** Exactly one phantom column. |
| "10 025 columns … 698 phantom columns" | `get_snapshot_table_schema('dbo','ScriptData')` | **CORRECTED.** `ScriptData` has **1** column (`ResultSet`), no duplicate — the duplication is limited to tables carrying an identity `Id`. Total inflation ≤ 698 and unmeasured. |
| `list_pending_migrations` counts the snapshot class as a migration | repeat call | **CONFIRMED** — `["20261104165535_us-116152-1_1","LibDbContextModelSnapshot"]`. |
| `20261104165535_us-116152-1_1` is genuinely pending | `__EFMigrationsHistory` via `database_query` | **CONFIRMED** — 205 applied rows; `COUNT(*) WHERE MigrationId='20261104165535_us-116152-1_1'` → **0**. |
| `get_live_schema_fingerprint` returns the snapshot hash | compared with `get_snapshot_fingerprint` | **CONFIRMED** — both `sha256:7ccb039a01aaa81d`, source `ef-migration-snapshot`. |
| `get_ef_entity_details` == `get_snapshot_table_schema` | compared payloads | **CONFIRMED** — identical except the `source` label. |
| `get_openapi_schema` cannot resolve a name | 4 names attempted | **CONFIRMED** — all `not_found`. |
| `diff_openapi_runtime_routes` emits `[controller]` templates | inspected payload | **CONFIRMED** — hundreds of `…/[controller]/…` entries. |
| `compare_schema_sources` flags every column | `table:"B_Loan"` | **CONFIRMED** — 25/25 `type_mismatch`. |

**Additional defect found while verifying:** response shape is inconsistent across tables. Tables with a primary key include `"primaryKey":{"columns":[…]}`; `dbo.ScriptData` **omits the `primaryKey` property entirely** instead of returning `null` or an empty object. Consumers that index `data.primaryKey.columns` throw on keyless tables.

---

# Remediation: merge, fix, remove

> The verdict table above describes **current behaviour**; the tables below describe **what to do**. They can disagree by design: a tool may "work" and still be removed because a sibling already duplicates it.

## Merge

| Keep | Absorb | Why they are one capability |
|---|---|---|
| `search_ef_entities` | `search_snapshot_tables` | Byte-identical output for the same filter — two names, one implementation. |
| `get_snapshot_table_schema` | `get_ef_entity_details` | Returns the same snapshot object; the "EF entity" variant cannot read the compiled model. |
| `get_snapshot_info` *(new)* | `get_snapshot_status`, `get_snapshot_summary`, `get_snapshot_fingerprint`, `list_model_snapshots` | All four answer "what snapshot is loaded and what does it contain?" — four round-trips for one fact set. |
| `get_server_info` *(new)* | `get_mcp_capabilities`, `get_agent_environment_warnings`, `get_security_policy_summary` | Static/diagnostic metadata about the same process; no consumer needs them separately. |
| `refresh_discovery_catalog` *(extended)* | `invalidate_metadata_cache`, `get_discovery_fingerprints` | Invalidate → repopulate → report is one operation; today it takes three calls and the third never agrees with the second. |
| `search_api_endpoints` | `get_api_endpoint_details`, `resolve_endpoint_pattern` | All three return the identical endpoint object; only the lookup key differs. One tool accepting `operationId` \| `method+route` \| `patterns`. |
| `execute_api` *(new)* | `execute_api_readonly`, `execute_api_mutation`, `build_api_request_preview` | One entry point with `dryRun` and method dispatch; the read/write split is already a policy concern inside the mutation tool. |
| `generate_report` *(new)* | `generate_bug_report`, `generate_schema_inventory_report`, `generate_endpoint_test_scenarios` | Three pure Markdown emitters with no shared state; one tool with `kind`. |
| `list_migrations` | `list_pending_migrations` | Pending = compiled − applied; a flag, not a tool (and today it inherits the snapshot bug). |
| `compare_schema_sources` | `detect_pending_model_changes` | Both are drift questions; the second is permanently `unavailable` and already redirects to the first. |

## Fix

| Priority | Tool | Defect |
|---|---|---|
| **P0** | *(snapshot projection)* | Duplicate `Id` on every table with an identity key; FK `principalTable:"<unresolved>"` with empty `principalColumns`; missing `primaryKey` on keyless tables. Corrects the totals, all four schema readers and the inventory report at once. |
| **P0** | `compare_schema_sources` | 100 % false positives from unnormalized store types (`int`/`int(4)`, `bit`/`bit(1)`, `rowversion`/`timestamp(8)`). |
| **P1** | `diff_openapi_runtime_routes` | `[controller]` templates reported as routes; no `stale_documented_endpoint` direction; every finding is `severity:"review"`. |
| **P1** | `list_migrations` | Emits `LibDbContextModelSnapshot` as a compiled migration. |
| **P1** | `get_openapi_schema` | No discoverable component names and no `list_schemas` companion; documents inline responses without `$ref`. |
| **P2** | `get_snapshot_table_schema` | Emits the malformed snapshot model verbatim (inherits P0). |
| **P2** | `refresh_discovery` | Must report what changed and fingerprint `openapi` (never recorded today). |
| **P3** | `generate_endpoint_test_scenarios` | Descriptions only — no concrete values, no expected status codes. |
| **P3** | *(all)* | `confidence:"high"` on `source_unavailable`, `not_found` and policy rejections; error codes `invalid_filter` / `not_authorized` are semantically wrong. |

## Remove (no replacement)

| Tool | Why it is not required |
|---|---|
| `get_live_schema_fingerprint` | Never measures the live schema — returns the snapshot hash under a name asserting a measurement. `get_snapshot_fingerprint` already provides that value honestly. |
| `search_snapshot_tables` | A second name for `search_ef_entities`; keeping both guarantees they drift apart. |
| `get_ef_entity_details` | Cannot read the EF model (host limitation) and duplicates `get_snapshot_table_schema`. Keeping it is actively misleading. |
| `detect_pending_model_changes` | Unconditionally `"unavailable"` in this host. Its message is exemplary, but a tool that can never answer belongs in documentation, not in the callable surface. |

**Resulting surface:** 35 → **17 tools** (13 existing names retained or used as merge targets + 4 new consolidated ones); **18 merged away**; **4 removed**.

## Per-tool action list (complete, 35/35)

| # | Tool | Action |
|---|---|---|
| 1 | `build_api_request_preview` | **Merge** → `execute_api` (`dryRun`) |
| 2 | `compare_schema_sources` | **Keep + Fix** (absorbs `detect_pending_model_changes`) |
| 3 | `detect_pending_model_changes` | **Remove** |
| 4 | `diff_openapi_runtime_routes` | **Keep + Fix** |
| 5 | `docker_logs` | **Keep** (environment-gated; message already correct) |
| 6 | `docker_ps` | **Keep** (environment-gated) |
| 7 | `execute_api_mutation` | **Merge** → `execute_api` |
| 8 | `execute_api_readonly` | **Merge** → `execute_api` |
| 9 | `generate_bug_report` | **Merge** → `generate_report` |
| 10 | `generate_endpoint_test_scenarios` | **Merge** → `generate_report` |
| 11 | `generate_schema_inventory_report` | **Merge** → `generate_report` |
| 12 | `get_agent_environment_warnings` | **Merge** → `get_server_info` |
| 13 | `get_api_endpoint_details` | **Merge** → `search_api_endpoints` |
| 14 | `get_discovery_fingerprints` | **Merge** → `refresh_discovery` |
| 15 | `get_ef_entity_details` | **Remove** |
| 16 | `get_live_schema_fingerprint` | **Remove** |
| 17 | `get_mcp_capabilities` | **Merge** → `get_server_info` |
| 18 | `get_openapi_schema` | **Keep + Fix** (add `list_schemas`) |
| 19 | `get_security_policy_summary` | **Merge** → `get_server_info` |
| 20 | `get_snapshot_fingerprint` | **Merge** → `get_snapshot_info` |
| 21 | `get_snapshot_status` | **Merge** → `get_snapshot_info` |
| 22 | `get_snapshot_summary` | **Merge** → `get_snapshot_info` |
| 23 | `get_snapshot_table_schema` | **Keep + Fix** (canonical schema reader) |
| 24 | `list_dbcontexts` | **Keep** (only tool that reveals the 3-context split) |
| 25 | `list_migrations` | **Keep + Fix** (absorbs pending) |
| 26 | `list_model_snapshots` | **Merge** → `get_snapshot_info` |
| 27 | `list_openapi_documents` | **Keep** (entry point for document discovery) |
| 28 | `list_pending_migrations` | **Merge** → `list_migrations` |
| 29 | `refresh_discovery_catalog` | **Keep** (merge target) |
| 30 | `search_api_endpoints` | **Keep** (merge target) |
| 31 | `search_ef_entities` | **Keep** (merge target) |
| 32 | `search_snapshot_tables` | **Remove** |
| 33 | `resolve_endpoint_pattern` | **Merge** → `search_api_endpoints` |
| 34 | `validate_response_status` | **Keep** (pure, correct) |
| 35 | `invalidate_metadata_cache` | **Merge** → `refresh_discovery` |
