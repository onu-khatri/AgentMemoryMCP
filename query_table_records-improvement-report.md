# aspnet_intel `query_table_records` — Improvement Report

**Date:** 2026-10-30
**Author:** onu-api-qa-agent (API QA Orchestrator)
**Audience:** AgentMcpHelper / aspnet_intel MCP tooling team
**Status:** For review — actionable improvements to the `query_table_records` tool

---

## 1. Purpose

This report documents real-world friction encountered while using `aspnet_intel_query_table_records` to resolve foreign-key (FK) values against `S_` / `SR_` setup tables (the pervasive `Id → Code` lookup pattern in the MIDA domain). It lists the exact requests sent, the errors returned, the root causes, and concrete recommendations to make the tool more usable and less error-prone.

The task was: *"Get all related information for Loan Id 2, and where an FK points to a `S_`/`SR_` setup table, show the `Code` value instead of the raw Id."*

---

## 2. Requests sent and outcomes

### Request A — single-table read (SUCCESS)
```json
{
  "schema": "loan",
  "table": "B_Loan",
  "projection": { "columns": [ {"column":"Id"}, {"column":"BankId"}, "...": "..." ] },
  "filters": { "column": {"column":"Id"}, "comparison":"Equals", "value": 2 }
}
```
✅ **Success.** Returned Loan Id 2 with all FK ids (`CustomerId=1`, `AreaId=2`, `RateTypeId=1`, `WorkflowMacrostatusId=1`, `WorkflowStatusId=7`, `WorkflowTypeId=2`).

### Request B — multi-table JOIN (SUCCESS at SQL level, UNUSABLE result)
```json
{
  "schema": "loan", "table": "B_Loan", "alias": "l",
  "filters": { "column": {"column":"Id","tableAlias":"l"}, "comparison":"Equals", "value": 2 },
  "joins": [
    {"schema":"core","table":"S_Customer","alias":"c","type":"Left","on":{...}},
    {"schema":"profiling","table":"S_Area","alias":"a","type":"Left","on":{...}},
    {"schema":"loan","table":"S_RateType","alias":"rt","type":"Left","on":{...}},
    {"schema":"loan_workflow","table":"S_WorkflowStatusLoan","alias":"ws","type":"Left","on":{...}},
    {"schema":"loan_workflow","table":"S_WorkflowTypeLoan","alias":"wt","type":"Left","on":{...}},
    {"schema":"loan_workflow","table":"S_WorkflowMacrostatusLoan","alias":"wm","type":"Left","on":{...}}
  ],
  "projection": { "columns": [
    {"column":"Id","tableAlias":"l"}, {"column":"BankId","tableAlias":"l"},
    {"column":"Code","tableAlias":"c"}, {"column":"Code","tableAlias":"a"},
    {"column":"Code","tableAlias":"rt"}, {"column":"Code","tableAlias":"ws"},
    {"column":"Code","tableAlias":"wt"}, {"column":"Code","tableAlias":"wm"}
  ]}
}
```
⚠️ **SQL executed correctly**, but the response flattened all six `Code` columns into a single `"Code"` key. Only one value (`"ABC"` = Customer code) was visible; the other five codes were silently lost. The `columns` array also listed bare names with no table qualifier, so provenance was unrecoverable.

### Request C — single-table lookup, missing schema/table (FAILED, repeated)
```json
{ "filters": { "column": {"column":"Id"}, "comparison":"Equals", "value": 7 }, "limit": 5 }
```
❌ **Error:** `"schema and table must be valid identifiers."`

### Request D — with schema/table + `limit` (FAILED)
```json
{
  "schema": "loan_workflow", "table": "S_WorkflowStatusLoan",
  "filters": { "column": {"column":"Id"}, "comparison":"Equals", "value": 7 },
  "limit": 5
}
```
❌ **Error:** `"OFFSET/FETCH paging requires an ORDER BY clause."`

### Request E — with schema/table + `limit` + `orderBy` (FAILED)
```json
{
  "schema": "loan_workflow", "table": "S_WorkflowStatusLoan",
  "filters": { "column": {"column":"Id"}, "comparison":"Equals", "value": 7 },
  "limit": 5,
  "orderBy": [ {"column":{"column":"Id"},"direction":"Ascending"} ]
}
```
❌ **Error:** `"schema and table must be valid identifiers."` — **misleading**: schema and table *were* supplied, yet the same "must be valid identifiers" error was returned. This made it impossible to tell whether the values were wrong or something else failed.

---

## 3. Issues encountered

| # | Issue | Severity | Root cause |
|---|-------|----------|-----------|
| 1 | Duplicate column names collapse in the flat response (six `Code` columns → one `"Code"` key) | High | No column aliasing; response flattens by column name only |
| 2 | Error message `"schema and table must be valid identifiers"` is misleading — fires for *missing* fields AND for *present-but-other-error* cases | High | One generic message reused for multiple distinct failure modes |
| 3 | `limit` silently requires `orderBy` (OFFSET/FETCH coupling) | Medium | Paging implementation couples `limit` to `orderBy`; not documented |
| 4 | `orderBy` column shape unclear; no example in the tool description | Medium | No inline example; `query_table_records_examples` exists but is separate |
| 5 | No column alias support in projection | High | Projection column schema has no `alias` field |
| 6 | Flat result loses table provenance (bare column names, no qualifier) | Medium | Response does not qualify columns by table/alias |

---

## 4. Why the agent got stuck in a retry loop

The loop was a **feedback failure**, not a fundamental blocker:

1. Sent Request C (missing schema/table) → `"schema and table must be valid identifiers."`
2. Attempted to fix by adding schema/table, but in several attempts still omitted them (agent error).
3. When schema/table *were* added (Requests D/E), got **different** errors (`OFFSET/FETCH requires ORDER BY`, then `"must be valid identifiers"` again).
4. The **same error message** appearing for both "fields missing" and "fields present but another field invalid" destroyed the ability to self-correct — the agent could not tell whether it was making progress.

The JOIN (Request B) actually worked at the SQL level; it was the **response flattening** that made it unusable, which pushed the agent back to individual lookups, where the loop occurred.

---

## 5. Recommendations

### High priority (blocked real work)
1. **Support column aliases in projection** — e.g. `{"column":"Code","tableAlias":"c","alias":"CustomerCode"}` so joined columns do not collapse. This alone would have allowed the task to complete in a single JOIN.
2. **Return precise, distinct error messages:**
   - `"schema is required"` / `"table is required"` (when missing)
   - `"schema 'X' not found"` / `"table 'Y' not found"` (when invalid)
   - `"limit requires orderBy"` (when paging is misconfigured)
   - Never reuse one generic message for multiple distinct failure modes.
3. **Preserve column provenance in the response** — qualify columns as `tableAlias.column` (or return a `columns` array of objects with `table`/`alias`), so a flat row is unambiguous.

### Medium priority
4. **Document the `limit` ↔ `orderBy` coupling** in the tool description (or auto-append a default `ORDER BY` when `limit` is present).
5. **Add a worked multi-table JOIN example** to `query_table_records_examples` showing aliased columns and how the response names them.
6. **Validate the whole request up front** and return *all* validation errors at once (e.g. `"missing schema; limit requires orderBy"`) so callers converge in one round-trip.

### Nice to have
7. Consider a convenience "resolve FK to Code" capability, since the `S_`/`SR_` setup-table pattern (`Id → Code`) is pervasive in this domain — a product decision, not a bug.

---

## 6. Summary

The tool's JOIN capability is fundamentally sound, but two things made it unusable for this task:

- **(a)** Duplicate column names collapse in the flat response (no aliasing / no provenance).
- **(b)** A single misleading error message that the agent could not disambiguate, which trapped it in a retry loop.

Fixing **column aliasing** and **precise error messages** would resolve both issues and materially improve the tool's usability for FK-resolution and multi-table queries.