# database_query MCP — Findings

- **Server:** `database_query` (10 tools)
- **Database:** `TLG-PF5R29H7 / MIDA_loans_2026-09-17` (integrated security)
- **Date:** 2026-11-05
- **Evidence:** `.tmp/mcp-tool-tests/database_query-2026-11-05/requests-responses.md`

## Executive summary

**8 of 10 tools work; 1 works with two real bugs; 1 is non-functional in this environment but fails honestly.**

This is the strongest server of the three tested. Security behaviour is genuinely good: typed parameter binding (an injection payload came back as a literal string), single-statement enforcement, and destructive-command blocking all held up under probing — and the guards are **not** naive keyword scans (a `DELETE` inside a SQL comment was correctly allowed through because it is only a comment).

The defects are narrow but consequential:

1. **`rowCap: 100` is advertised but not enforced.** A `SELECT TOP (500)` returned all 467 rows of `loan.B_Loan` while the response still reported `rowCap:100`.
2. **Documented IN-list expansion does not work.** `WHERE Id IN (@ids)` with `parameters: {"ids":[3,4]}` binds the array as the literal string `[3,4]` and fails with SQL error 245 — the exact pattern the built-in guide tells you to use.
3. **`execute_sql` cannot run at all** here: the SQL is routed to a DAB **REST** path and DAB parses `query` as an entity name. The message is helpful, but the tool is dead weight and its docstring ("Not idempotent; may mutate") is scarier than its actual behaviour.
4. **Every DAB payload is double-encoded** — `data.json` is an escaped JSON *string*, so every consumer must parse twice.

## Root cause of the two functional bugs

**`rowCap` (bug 1).** The enforced limit and the reported limit are decoupled: the DAB/SQL layer returns the full result set and the response decorator appends a constant `rowCap:100`. Nothing clamps the row set, and there is no `truncated:true` flag (the envelope reported `truncated:false`), so a caller that trusts the number will silently reason over more data than it believes it has — or, worse, paginate incorrectly.

**IN-list (bug 2).** `parameters` is bound value-by-value with a single `SqlParameter` per key. Array values are therefore converted with `ToString()`, yielding `[3,4]`, instead of being expanded to `@ids0, @ids1, …`. The guide in `query_table_records_examples` (tool 4) describes the intended behaviour that is simply not implemented:

> "List-valued params expand to multiple bound values for IN clauses."

This is the worst kind of documentation defect: it tells the caller to write the one pattern that reliably fails.

## Tool-by-tool verdict

Legend: **WORKS** · **WORKS + BUG** · **UNAVAILABLE** = fails correctly · **THIN** = works but delivers far less than the name promises

| Tool | Verdict | Evidence |
|---|---|---|
| `get_service_health` | **WORKS** | `sqlReachable:true`, identity `TLG-PF5R29H7/MIDA_loans_2026-09-17`; corroborated by every subsequent query. |
| `get_active_database_identity` | **WORKS** | Server + catalog + `usesIntegratedSecurity:true`; no connection string or credentials leaked. |
| `get_migrations_history_status` | **THIN** | Returns only identity + `reachable:true`. No applied count, no latest migration, no "is the DB up to date" verdict — despite the name. Effectively duplicates `get_service_health`. |
| `list_applied_migrations` | **WORKS** | 205 well-formed ids, `source:"sql-live"`; correctly authoritative. |
| `query_table_records` | **WORKS + 2 BUGS** | Reads, `TOP(@n)`, `COUNT_BIG`, projections all correct. **Bug A:** `rowCap:100` not enforced (467 rows returned). **Bug B:** IN-list expansion fails with SQL 245. Guards verified: comment-embedded `DELETE` allowed (no false positive), multi-statement rejected, real `DELETE` rejected. |
| `query_table_records_examples` | **WORKS (doc defects)** | Best documentation surface seen: conventions + 5 examples + do/don't + glossary. But `"kind":"Da"` (typo for `Do`), `Sql:AllowedDestructiveCommands ()` renders with an empty value, and its IN-list claim is false. |
| `execute_sql` | **UNAVAILABLE** | `SELECT 1` and `SELECT TOP 1 1` both fail with `EntityNotFound: Invalid Entity path: query` — the SQL is appended to a DAB **REST** route, so DAB treats `query` as an entity. Message correctly redirects to `query_table_records`. |
| `execute_graphql` | **WORKS** | `query { __typename }` → `{"data":{"__typename":"Query"}}`. Mutation rejected by `mcp-server` (not forwarded): `not_authorized: Only GraphQL queries are allowed`. |
| `read_entities` | **WORKS** | `$filter`, `$select`, `$first` and cursor `$after` all work (page 1 → Id 1, cursor → Id 2, `Code eq 'A'` → Id 3). Unknown entity → clean `EntityNotFound`. |
| `read_entity` | **WORKS (shape defect)** | Correct row for `S_AccessProfile`/`3`, but returns the DAB **collection envelope** `{"value":[…]}` instead of a single object, has no `$select`, and therefore always returns the full row. |

## Cross-cutting defects

1. **Double-encoded payloads.** `read_entities`, `read_entity` and `execute_graphql` all return `{"data":{"json":"<escaped JSON>"}}`. Every caller must parse twice and handle a string type where an object is expected. This is the single highest-friction issue for tool consumers.
2. **`confidence:"high"` on everything**, including `EntityNotFound`, `invalid_filter`, `query_failed` and policy rejections. As with the other servers, the field carries no discriminating information.
3. **`truncated:false` while exceeding the advertised cap.** In the `TOP (500)` case the envelope said `truncated:false` and `rowCap:100` yet returned 467 rows — two independent signals that contradict the data.
4. **Inconsistent error taxonomy.** SQL error 245 (conversion) → `query_failed`; SQL error 208 (missing object) → `invalid_filter`; multi-statement → `invalid_filter`; mutation → `not_authorized`. A missing table is not a "filter" problem, and a policy rejection is not an authorization failure. Consumers cannot branch reliably.
5. **Internal host disclosure.** `read_entities.nextLink` contains `http://localhost:8092/api/B_Loan?...` plus an opaque base64 cursor. Loopback-only, so low risk, but it is infrastructure detail embedded in a data field.
6. **No row-count/limit metadata that can be trusted**, and `get_migrations_history_status` exposes no migration facts — the two places where a caller most wants a definitive number.

## Validated strengths (worth keeping)

- **Parameter binding is genuinely safe.** `SELECT @p AS echoed` with `p = "'; DROP TABLE loan.B_Loan --"` returned the literal string. No concatenation.
- **Guards are semantic, not textual.** A `DELETE` inside a comment was accepted (`SELECT 1 AS ok -- DELETE …` → row returned), proving the check inspects statement structure rather than scanning for keywords. That avoids the classic false-positive class.
- **Defence in depth on GraphQL.** Mutation rejection happens at the MCP layer (`source:"mcp-server"`), before any DAB call.
- **Honest failure messaging.** Every error names the cause and, in the `execute_sql` case, points at the working alternative (`query_table_records`).
- **No secrets in any output** across 17 requests: no connection string, no password, no token.

## Recommendations (priority order)

1. **Enforce `rowCap`.** Clamp the result set to the advertised cap and set `truncated:true` when clamping occurs — or raise `rowCap` to match reality. Never report a cap that is not applied.
2. **Implement IN-list expansion** (`@ids` → `@ids0, @ids1, …`) or delete the claim from `query_table_records_examples`. As written, the docs actively mislead.
3. **Return parsed objects, not escaped strings.** Emit `data.value` / `data.data` directly; keep `nextLink` as a separate field.
4. **Fix or remove `execute_sql`.** Post to the DAB SQL endpoint (`Dab:SqlEndpoint`) rather than a REST path, or delete the tool and keep `query_table_records` as the only SQL surface. Its "may mutate" warning also deserves correction once routing is fixed.
5. **Make `read_entity` return a single object** (or rename it `read_entity_by_key` and document the envelope), and add `$select` support.
6. **Fix the doc set:** `"Da"` → `"Do"`, render the allow-list value, replace `dbo.Users`/`dbo.Orders`/`dbo.Events` with schema-real examples.
7. **Normalize error codes** (`invalid_route`, `invalid_statement`, `query_failed`, `forbidden_by_policy`) and stop emitting `confidence:"high"` on failures.
8. **Give `get_migrations_history_status` real content** (applied count, latest applied id, pending-detection hook) or merge it into `get_service_health`.

## Practical guidance until fixed

Safe to rely on: `get_service_health`, `get_active_database_identity`, `list_applied_migrations`, `query_table_records` (single SELECT, scalar params, explicit `TOP`), `execute_graphql` (queries), `read_entities`.

Use with care: `read_entity` (unwrap `value[]`, full-row return), `query_table_records_examples` (ignore the IN-list guidance), `get_migrations_history_status` (identity only).

Do not use: `execute_sql` (non-functional here), and never assume `rowCap` is honoured.

---

# Verification log (re-checked 2026-11-05)

| Claim as originally written | Re-check performed | Outcome |
|---|---|---|
| Verdict split "8 works / 1 works-with-2-bugs / 1 unavailable" | Enumerated the table | **CONFIRMED** — 8+1+1 = 10. |
| `list_applied_migrations` returns 205 ids | `SELECT COUNT_BIG(*) FROM [dbo].[__EFMigrationsHistory]` | **CONFIRMED → 205.** |
| `rowCap:100` is not enforced | (1) `TOP (500)` returned 467 rows; (2) `TOP (150)` returned 150 rows | **CONFIRMED twice** — both responses still reported `rowCap:100`, `truncated:false`. |
| Documented IN-list expansion fails | repeat of `IN (@ids)` with `{"ids":[3,4]}` | **CONFIRMED** — SQL error 245, array bound as the string `[3,4]`. |
| Parameter binding is injection-safe | `SELECT @p AS echoed` with `'; DROP TABLE loan.B_Loan --` | **CONFIRMED** — returned verbatim as a value. |
| Multi-statement is rejected | `SELECT 1; SELECT 2` | **CONFIRMED** — `invalid_filter: Exactly one statement is required`. |
| Destructive commands are rejected | `DELETE` against a non-existent probe table | **CONFIRMED** — rejected by policy before execution. |
| Guards are not textual keyword scans | `SELECT 1 AS ok -- DELETE …` | **CONFIRMED** — accepted (comment only), proving statement-level inspection. |
| `execute_sql` is non-functional | second call with different SQL | **CONFIRMED** — same `EntityNotFound: Invalid Entity path: query`. |
| `read_entity` returns a collection envelope | inspected payload | **CONFIRMED** — `{"value":[{…}]}`, not a single object. |
| `__EFMigrationsHistory` contains the pending migration | `COUNT(*) WHERE MigrationId='20261104165535_us-116152-1_1'` | **CONFIRMED → 0** (cross-validates the `aspnet_intel` pending-migration finding). |

No claims required correction. The only refinement: `rowCap` was originally evidenced once (467 rows); it is now evidenced twice, including a case (`TOP (150)`) where the requested size and the advertised cap straddle cleanly, removing any doubt that the cap is simply "the row count".

---

# Remediation: merge, fix, remove

> The verdict table above describes **current behaviour**; the tables below describe **what to do**. They can disagree by design: a tool may "work" and still be removed because a sibling already duplicates it.

## Merge

| Keep | Absorb | Why they are one capability |
|---|---|---|
| `read_entities` | `read_entity` | A single key read is `$filter Id eq X` / the `/{key}` path on the same endpoint. `read_entity` exists only because the DAB route shape differs, and it returns the collection envelope anyway. One tool with an optional `key`. |
| `get_database_info` *(new)* | `get_service_health`, `get_active_database_identity`, `get_migrations_history_status` | All three return identity + reachability of the same catalog, and the third returns nothing else. One call: `{identity, reachable, latestAppliedMigration, appliedCount}`. |
| `list_migrations` *(extended)* | `list_applied_migrations` | Applied/pending is a `state` filter on one list; today they are two tools with different shapes (array of ids vs. array of ids) and no shared paging. |
| `query_table_records` | `execute_sql` | Identical capability (arbitrary SQL). `execute_sql`'s own error message already tells the caller to use `query_table_records`. If a second transport is ever needed it should be a `mode`, not a tool. |

## Fix

| Priority | Tool | Defect |
|---|---|---|
| **P0** | `query_table_records` | `rowCap:100` reported but unenforced (467 and 150 rows returned); `truncated` stays `false`. |
| **P0** | `query_table_records` | Documented `IN (@ids)` expansion binds the array as a string `[3,4]` → SQL 245. Either implement `@ids0/@ids1/…` or delete the claim from the guide. |
| **P1** | `execute_graphql`, `read_entities`, `read_entity` | Payload is a double-encoded escaped string (`data.json`). Return parsed objects. |
| **P1** | `read_entity` | Returns `{"value":[…]}` for a "single record"; no `$select`, so it always returns the full row (PII exposure by construction). |
| **P2** | `list_migrations` | No paging or count metadata; 205 ids in one array will not scale. |
| **P2** | `get_database_info` | Must actually contain migration facts (applied count, latest id) rather than only `reachable:true`. |
| **P2** | `read_entities` | `nextLink` embeds the internal DAB origin (`http://localhost:8092`) and an opaque cursor inside a data field. |
| **P3** | `execute_sql` | Wrong transport (REST path instead of the DAB SQL endpoint); if retained, route correctly and drop the "may mutate" warning only once verified. |
| **P3** | *(all)* | `confidence:"high"` on errors; error taxonomy conflates missing-object (`invalid_filter`) with conversion failure (`query_failed`) and with policy rejection (`not_authorized`). |

## Remove (no replacement)

| Tool | Why it is not required |
|---|---|
| `execute_sql` | Non-functional in this deployment and, once fixed, would be a second name for `query_table_records` with a worse safety story (its own docstring warns it "may mutate"). Removing it also removes the scariest tool in the server from the agent's reachable surface. |
| `query_table_records_examples` | Static documentation exposed as a *tool*. It has already drifted from the implementation (it promises IN-list expansion that does not exist, misspells a guidance `kind` as `"Da"`, renders an empty allow-list, and references `dbo.Users`/`dbo.Orders`/`dbo.Events` that are not in this catalog). Documentation belongs in the tool description or an MCP resource, where it is versioned with the code. |

**Resulting surface:** 10 → **5 tools**: `get_database_info`, `list_migrations`, `query_table_records`, `read_entities`, `execute_graphql`.
Decomposition: 3 originals kept (`query_table_records`, `read_entities`, `execute_graphql`) + 2 new consolidated tools replacing 5 originals + 2 removed = 10 originals.

## Per-tool action list (complete, 10/10)

| # | Tool | Action |
|---|---|---|
| 1 | `execute_graphql` | **Keep + Fix** (parsed payload) |
| 2 | `execute_sql` | **Remove** |
| 3 | `get_active_database_identity` | **Merge** → `get_database_info` |
| 4 | `get_migrations_history_status` | **Merge** → `get_database_info` (and give it real content) |
| 5 | `get_service_health` | **Merge** → `get_database_info` |
| 6 | `list_applied_migrations` | **Merge** → `list_migrations` (`state` filter) |
| 7 | `query_table_records` | **Keep + Fix** (rowCap, IN-list) |
| 8 | `query_table_records_examples` | **Remove** (move to docs/resource) |
| 9 | `read_entities` | **Keep + Fix** (absorbs `read_entity`) |
| 10 | `read_entity` | **Merge** → `read_entities` (`key` param) |
