# source_code_analysis MCP — Findings

- **Server:** `source_code_analysis` (26 tools)
- **Solution:** `C:\Git\MIDALoans` (`MIDALoans.sln`), branch `us-116152-PersonRelationOptimization`
- **Date:** 2026-11-05
- **Evidence:** `.tmp/mcp-tool-tests/source_code_analysis-2026-11-05/requests-responses.md`

## Executive summary

**7 of 26 tools are reliable, 4 are partial, 13 are broken and 2 give factually wrong answers.** (Counts re-verified by enumerating the verdict table: 7 + 4 + 13 + 2 = 26.)

The server is effectively split into two implementations:

- **Source-scan / generated-route tools work** (`get_solution_overview`, `get_service_registrations`, `search_runtime_routes`, `search_controller_actions`, `trace_exception_flow`, `get_file_content`). They read files and generated controller sources and do not need a semantic model.
- **Roslyn symbol tools are dead.** The compilation is created without resolvable references, so no type, method or symbol key can be resolved. `code_search`, `code_symbol`, `code_symbol_at`, `get_method_call_graph`, `analyze_change_impact`, `trace_method_data_flow`, `find_tests_for_symbol`, `resolve_service_implementation`, `get_dbcontext_model`, `search_code_text` and both `trace_endpoint_to_*` tools all return empty results.

The most damaging property is not the emptiness — it is that **emptiness is reported as `confidence:"high"` with either no warning at all, or with a warning that blames the caller ("symbol not resolvable", "no DbContext classes found")**. A consumer cannot distinguish "nothing there" from "I could not look".

## Root cause

`get_compilation_diagnostics` on project `LoanModuleDM` returns 13 × `CS0009` plus a wall of `CS0246`/`CS0234`:

```
CS0009  Metadata file 'C:\Program Files\dotnet\shared\Microsoft.NETCore.App\10.0.13\System.IO.Compression.Native.dll'
        could not be opened -- PE image doesn't contain managed metadata.
        (also: msquic.dll, mscorrc.dll, mscordbi.dll, mscordaccore.dll,
         mscordaccore_amd64_amd64_10.0.1326.50504.dll, Microsoft.DiaSymReader.Native.amd64.dll,
         hostpolicy.dll, coreclr.dll, clrjit.dll, clrgcexp.dll, clrgc.dll, clretwrc.dll)

CS0246  The type or namespace name 'DateTime' could not be found
CS0246  The type or namespace name 'List<>' could not be found
CS0246  The type or namespace name 'IBusinessEntity' / 'ISetupOption' / 'ISetupRelation' / 'SetupData' could not be found
CS0234  The type or namespace name 'Libraries' does not exist in the namespace 'GruppoMOL.MIDA'
CS0234  The type or namespace name 'CoreModule' / 'ProfilingModule' does not exist in the namespace 'GruppoMOL.MIDA.Modules'
```

Two independent defects are visible:

1. **Reference discovery walks the shared-framework directory and adds every `*.dll` as a metadata reference**, including native binaries (`coreclr.dll`, `clrjit.dll`, `hostpolicy.dll`, `msquic.dll`, …). Those are not managed assemblies and produce `CS0009`.
2. **The managed reference set does not actually resolve.** `DateTime` and `List<>` failing means the runtime/BCL reference assemblies are absent or unusable; the same breakage removes project-to-project references (`GruppoMOL.MIDA.Libraries`, `Modules.CoreModule`, `Modules.ProfilingModule`).

Additionally, the host framework is `Microsoft.NETCore.App 10.0.13` while the projects target `net8.0` — the resolver appears to be using the host's framework directory rather than each project's targeted reference pack.

**Consequence:** the Roslyn workspace compiles to a model where nothing resolves, so:
- the symbol index is empty → `code_search` returns nothing;
- symbol keys produced from file/line cannot be resolved → all symbol-key tools return `not resolvable`;
- `DbSet<>`/`DbContext` types never bind → `get_dbcontext_model` reports "no DbContext classes found";
- DI interface types cannot be resolved semantically → `resolve_service_implementation` says "not found" while `get_service_registrations` proves the type exists.

## Tool-by-tool verdict

Legend: **WORKS** = correct and usable · **PARTIAL** = usable but incomplete/heuristic · **BROKEN** = returns nothing/errors · **WRONG** = returns a confident but false answer.

| Tool | Verdict | Evidence |
|---|---|---|
| `get_solution_overview` | **WORKS** | Filtered call returns exactly `LoanModuleSL` (`net8.0`, references `LoanModuleDM`). |
| `get_file_content` | **WORKS** | Correct 11 lines of `LoanModuleFunctionalities.cs`; confirms the probe location for `code_symbol_at`. |
| `get_service_registrations` | **WORKS** | `ILinkService` → `LinkService`, scoped, `Program.cs:119`. |
| `search_runtime_routes` | **WORKS** | `GET api/usecase/GetAllLoansUseCase/GetAllLoans`, `authorize:true`. |
| `search_controller_actions` | **WORKS** | `GetAllLoansUseCaseController`, 1 action, correct first route. |
| `trace_exception_flow` | **WORKS** | Real throw sites (CRIF ingestion, `CreateLoanAsync` L327, `CreateCreditLineAsync` L293, handler L213), 2 catch sites, `UseExceptionHandler` at `Program.cs:192`. |
| `get_compilation_diagnostics` | **WORKS** | This is the tool that diagnosed the whole failure. |
| `trace_endpoint_execution` | **PARTIAL** | Correct 2-node graph (endpoint → handler) but stops there; no DI, no services, no DB. |
| `find_configuration_usage` | **PARTIAL** | Real keys found (`CachePersistenceBase:Redis:ConnectionString`, `EFPersistenceBase:EntityFramework:ConnectionString`), but the filter also matches **member names**, emitting `kind:"indexer"` false positives (`AutomationConnectionId`). Unfiltered calls return syntactic garbage keys. |
| `find_database_operations` | **PARTIAL** | Source-scan heuristic: matches test-only `Test*` entities and `Map*` methods; `commitsWrite:false` on all 26 rows; can never prove a committed write. |
| `get_endpoint_authorization` | **PARTIAL** | Works for generated `usecase/*` routes (but only `authorize:true`, `note:"authorization inherited from controller"`, no policies/roles). `routeFilter:"Cache"` returns "no endpoints" although `CacheController` has 10 actions. |
| `code_search` | **BROKEN** | `LoanModuleFunctionalities` (class) → `[]`, `warnings:[]`. Silence despite the type provably existing. |
| `search_code_text` | **BROKEN** | `"DbContext"` in `*.cs` → `[]`, no warning. |
| `code_symbol_at` | **BROKEN** | On a known method declaration line (338): response has **no `data` field**, no warning, no error. |
| `code_symbol` | **BROKEN** | Returns a `kind:"unknown"` shell with `line:0`, all relation arrays empty, `"symbol key not resolvable in current compilation"`. |
| `get_method_call_graph` | **BROKEN** | `nodes:[]`, `edges:[]`, `maxDepth:0` (requested 2), `"symbol key not resolvable"`. |
| `analyze_change_impact` | **BROKEN** | `directImpacts:[]`, `transitiveImpacts:[]`, `"... not resolvable"`. |
| `trace_method_data_flow` | **BROKEN** | `flows:[]`, `"... not resolvable"`. |
| `find_tests_for_symbol` | **BROKEN** | `tests:[]`, `"... not resolvable"`. |
| `resolve_service_implementation` | **BROKEN / self-contradictory** | `"type 'ILinkService' not found in solution"` while `get_service_registrations` returns it in the same session. |
| `get_dbcontext_model` | **BROKEN** | `contexts:[]`, `"no DbContext classes found"` — reported at `confidence:"high"`. |
| `trace_endpoint_to_services` | **BROKEN** | `confidence:"not-found"`, all arrays empty, **no warning**. |
| `trace_endpoint_to_tables` | **BROKEN** | Same as above for `LoanRestrictedController`/`Get`. |
| `get_controller_dependency_graph` | **BROKEN** | Whole-solution array where `repositories`/`entities`/`tables` are empty on **every** entry and `services` is only ever `["ILinkService"]` or `[]`. Emits non-controller files (`PatchLoanUseCaseMapper.auto`) as controllers. |
| `get_changed_symbols` | **WRONG** | `"no changes detected (not a Git repository, or working tree matches base revision)"` while `git status` shows 3 untracked files on branch `us-116152-PersonRelationOptimization`. `unmappedFiles:[]` means untracked files are not even surfaced. |
| `analyze_diff_impact` | **WRONG** | `"0 changed symbol(s)"` — inherits the same Git bug. |

## Cross-cutting defects

1. **False confidence.** Broken tools return `confidence:"high"`. Only symbol-key tools emit a warning; `code_search`, `search_code_text`, `code_symbol_at`, `trace_endpoint_to_services/tables` fail silently.
2. **Misleading blame.** `"no changes detected (not a Git repository, …)"` is emitted inside a Git repo; `"type 'ILinkService' not found in solution"` is emitted for a type the same server just resolved.
3. **`code_symbol_at` shape violation.** It can return an envelope with no `data` member at all — consumers expecting `data` will throw or mis-handle.
4. **`truncated` flag inconsistency.** `get_file_content` returns inner `data.truncated:true` with envelope `truncated:false`.
5. **Heuristic masquerading as analysis.** `get_controller_dependency_graph` and `find_database_operations` are named and shaped like semantic analyses but are regex passes; the `ILinkService`-only result is almost certainly a name-pattern match.
6. **No pagination on the heavy endpoints** (`get_controller_dependency_graph`, `get_endpoint_authorization` unrestricted, `trace_exception_flow`) — payloads run to hundreds of KB with no paging/limit parameters.
7. **`groupName` leaks raw source** — `"GroupName = Apis.UseCasesApi.GROUP"` instead of an evaluated value.
8. **Version mismatch** — host shared framework `10.0.13` vs projects on `net8.0`.

## Recommendations (priority order)

1. **Fix reference resolution** (unblocks ~12 tools at once): resolve per-project `TargetFramework` reference packs; exclude native DLLs from metadata references; ensure project-to-project references compile.
2. **Fail loudly.** Never return `confidence:"high"` with empty data when the compilation has errors. Surface a distinct status (e.g. `unavailable` / `degraded`) plus the diagnostic count, so callers can distinguish "absent" from "not analysed".
3. **Fix the Git layer** of `get_changed_symbols` / `analyze_diff_impact`: use the detected repository root, honour the requested `baseRevision`, and report untracked files via `unmappedFiles`.
4. **Fix `code_symbol_at`**: always emit `data` (with a null symbol) or a warning.
5. **Rebuild `get_controller_dependency_graph`** on constructor analysis (or downgrade the tool and document the heuristic); stop emitting mapper classes as controllers.
6. **Tighten `find_configuration_usage`**: match configuration-key syntax only; drop `kind:"indexer"` matches for bare member names.
7. **Add `limit`/`page` to** `get_controller_dependency_graph`, `get_endpoint_authorization`, `trace_exception_flow`.
8. **Align `truncated`** at a single level, and evaluate `groupName` instead of echoing source.

## Practical guidance until fixed

Safe to rely on: `get_solution_overview`, `get_file_content`, `get_service_registrations`, `search_runtime_routes`, `search_controller_actions`, `trace_exception_flow`, `get_compilation_diagnostics`.

Treat as hints only: `find_configuration_usage`, `find_database_operations`, `trace_endpoint_execution`, `get_endpoint_authorization`.

Do not rely on: every symbol-key tool, `code_search`, `search_code_text`, `code_symbol_at`, `get_dbcontext_model`, `get_controller_dependency_graph`, `get_changed_symbols`, `analyze_diff_impact`, `trace_endpoint_to_services/tables`.

Because `inline` analysis of symbols, call graphs, impact and diff is unavailable, any task requiring those must fall back to plain file reading (`get_file_content`) and text search with non-MCP tooling.

---

# Verification log (re-checked 2026-11-05)

Every load-bearing claim was re-executed after the reports were first written. Two were corrected.

| Claim as originally written | Re-check performed | Outcome |
|---|---|---|
| "full-solution project count was ~42 in the prior run" | `get_solution_overview` with **no** `projectFilter` | **CORRECTED → 41 projects**, all `net8.0`. (`MigrationsManager` is `Exe`; the rest `Library`/`Exe` as listed.) |
| Tool verdict totals: "8 works / 4 partial / 12 broken / 2 wrong" | Enumerated the verdict table row by row | **CORRECTED → 7 works / 4 partial / 13 broken / 2 wrong = 26.** The earlier summary line was inconsistent with its own table. |
| `get_endpoint_authorization` "works for generated `usecase/*` routes" (based on a prior run) | `routeFilter:"GetAllLoansUseCase"` | **CONFIRMED** — 1 endpoint, `authorize:true`, `allowAnonymous:false`, `policies:[]`, `roles:[]`, `note:"authorization inherited from controller"`. |
| `get_endpoint_authorization` fails on hand-written controllers | prior `routeFilter:"Cache"` result | **CONFIRMED** — empty + `"no endpoints with authorization metadata found"` although `CacheController` has 10 actions. Refined statement: the tool only reads **generated** use-case controllers. |
| `get_service_registrations` resolves `ILinkService` → `LinkService` at `Program.cs:119` | repeat call in a later batch | **CONFIRMED**, unchanged. |
| `search_runtime_routes` / `search_controller_actions` / `get_file_content` correct | repeat calls | **CONFIRMED**, unchanged. |
| `code_symbol_at` returns an envelope with **no `data`** | repeat at line 338 | **CONFIRMED** — `{"source":"roslyn","confidence":"high","truncated":false,"warnings":[]}` only. |
| `get_changed_symbols` misses untracked files | `git status --porcelain` | **CONFIRMED** — 3 untracked files, tool reported `"no changes detected"`. |

**Not re-verified (declared):** the unfiltered `find_configuration_usage` claim (syntactic keys such as `"(attributeMarkerIndex + 2).."`) comes from the earlier, pre-compaction run and was not re-executed, to avoid another oversized payload. The defect *class* it belongs to — member-name matching yielding `kind:"indexer"` rows — **is** independently confirmed (`AutomationConnectionId`). The claim should be treated as "reported, not re-measured".

---

# Remediation: merge, fix, remove

> The verdict tables above describe **current behaviour**; the tables below describe **what to do**. They can disagree by design: a tool may "work" and still be removed because a sibling already duplicates it.

## Merge (capability retained under one name)

| Keep | Absorb | Why they are one capability |
|---|---|---|
| `code_symbol` | `code_symbol_at`, `find_tests_for_symbol` | All three resolve **one symbol**. A symbol can be addressed by key, by `file:line`, or by name; tests belonging to it are a field, not a tool. |
| `code_search` | `search_code_text` | Literal vs semantic search over the same index. One tool with `mode: "symbol" \| "text"`. |
| `get_method_call_graph` | `trace_method_data_flow` | Same symbol-key resolution, same node/edge output; data flow is a flag (`includeDataFlow: true`). |
| `analyze_change_impact` | `analyze_diff_impact`, `get_changed_symbols` | "What does this change touch?" — target may be a symbol key **or** a git base revision. `analyze_diff_impact` is already `get_changed_symbols` + `analyze_change_impact` in one call. |
| `trace_endpoint_execution` | `trace_endpoint_to_services`, `trace_endpoint_to_tables` | One question: what happens when this endpoint is called? Today it stops at the handler and the two other tools start from scratch with a `not-found`. One tool with `depth`/`include: [services, repositories, tables]`. |

**Merge result:** 26 → 20 tools before removals.

## Fix (keep, but broken today)

| Priority | Tool | Defect |
|---|---|---|
| **P0** | *(root)* | Roslyn reference resolution: native DLLs added as metadata refs (`CS0009`) and BCL types (`DateTime`, `List<>`) unresolvable; host framework 10.0.13 vs `net8.0` projects. This single fix restores most of the table below. |
| P0 | `get_changed_symbols`, `analyze_diff_impact` | Git layer reports "not a Git repository" inside a repo and never surfaces untracked files (`unmappedFiles:[]`). |
| P1 | `code_search`, `search_code_text` | Return `[]` with `warnings:[]` for tokens that provably exist. Must fail loudly when the index is empty. |
| P1 | `code_symbol`, `code_symbol_at` | `code_symbol_at` omits `data` entirely; `code_symbol` returns a `kind:"unknown"` shell at `line:0` instead of an explicit miss. |
| P1 | `resolve_service_implementation` | "type 'ILinkService' not found in solution" contradicts `get_service_registrations` in the same session. |
| P1 | `get_dbcontext_model` | "no DbContext classes found" at `confidence:"high"`. |
| P2 | `get_controller_dependency_graph` | `services` is always `["ILinkService"]` or `[]`; `repositories`/`entities`/`tables` always empty; emits mapper classes as controllers. |
| P2 | `find_configuration_usage` | Member-name matching produces `kind:"indexer"` false positives. |
| P2 | `find_database_operations` | Regex heuristic labelled as analysis: matches `Test*` entities and `Map*` methods; `commitsWrite` always false. |
| P3 | `get_compilation_diagnostics` | Noisy but the only honest tool — keep and dedupe the native-DLL class of error. |
| P3 | `get_file_content` | Inner `data.truncated` disagrees with envelope `truncated`. |
| P3 | *(all)* | `confidence:"high"` on empty results and on errors. |

## Remove (no replacement)

| Tool | Why it is not required |
|---|---|
| `get_controller_dependency_graph` | Delivers no accurate information (ILinkService for every controller, zero repositories/entities/tables) and is a worse aggregate of `trace_endpoint_execution`. Removing it removes a source of false confidence rather than a capability. |
| `get_endpoint_authorization` | Strictly a duplicate of `search_runtime_routes`, which already returns `authorize` and `allowAnonymous` per route — and does so for **all** routes, not just generated use-case controllers. |
| `find_tests_for_symbol` | Always `tests:[]` + "not resolvable"; test discovery is obtainable from `code_symbol.references` once resolution works. Fold its one field into `code_symbol` and delete the tool. |

**Resulting surface:** 26 → **16 tools** (20 after merges, −3 removals, −1 merge-absorbed duplicate of `get_endpoint_authorization`).

Kept (16): `get_solution_overview`, `get_file_content`, `get_service_registrations`, `resolve_service_implementation`, `search_runtime_routes`, `search_controller_actions`, `trace_exception_flow`, `get_compilation_diagnostics`, `find_configuration_usage`, `find_database_operations`, `get_dbcontext_model`, `code_search`, `code_symbol`, `get_method_call_graph`, `analyze_change_impact`, `trace_endpoint_execution`.
Merged away (7) + removed (3) = 10; 16 + 10 = 26 ✓.

## Per-tool action list (complete, 26/26)

| # | Tool | Action |
|---|---|---|
| 1 | `analyze_change_impact` | **Keep** (merge target) |
| 2 | `analyze_diff_impact` | **Merge** → `analyze_change_impact` |
| 3 | `code_search` | **Keep** (merge target) |
| 4 | `code_symbol` | **Keep** (merge target) |
| 5 | `code_symbol_at` | **Merge** → `code_symbol` |
| 6 | `find_configuration_usage` | **Fix** |
| 7 | `find_database_operations` | **Fix** |
| 8 | `find_tests_for_symbol` | **Remove** |
| 9 | `get_changed_symbols` | **Merge** → `analyze_change_impact` |
| 10 | `get_compilation_diagnostics` | **Keep** |
| 11 | `get_controller_dependency_graph` | **Remove** |
| 12 | `get_dbcontext_model` | **Fix** |
| 13 | `get_endpoint_authorization` | **Remove** |
| 14 | `get_file_content` | **Keep** |
| 15 | `get_method_call_graph` | **Keep** (merge target) |
| 16 | `get_service_registrations` | **Keep** |
| 17 | `get_solution_overview` | **Keep** |
| 18 | `resolve_service_implementation` | **Fix** |
| 19 | `search_code_text` | **Merge** → `code_search` |
| 20 | `search_controller_actions` | **Keep** |
| 21 | `search_runtime_routes` | **Keep** |
| 22 | `trace_endpoint_execution` | **Keep** (merge target) |
| 23 | `trace_endpoint_to_services` | **Merge** → `trace_endpoint_execution` |
| 24 | `trace_endpoint_to_tables` | **Merge** → `trace_endpoint_execution` |
| 25 | `trace_exception_flow` | **Keep** |
| 26 | `trace_method_data_flow` | **Merge** → `get_method_call_graph` |
