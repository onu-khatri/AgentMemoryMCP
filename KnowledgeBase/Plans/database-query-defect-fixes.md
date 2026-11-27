---
kind: implementation-plan
status: Approved
scope: defect-fix
change: database-query-tool-remediation
task: fix-database-query-defects
created_at: 2026-11-06
plan_version: 3
approved_by: automated-plan-review-approval
approved_at: 2026-11-06
approval_notes: "Plan review passed: requirements, architecture boundaries, security/injection safety, taxonomy, confidence, tests, and live validation are covered; no material ambiguity remains."
---

# Plan B — Fix database-query defects (SQL-only surface)

## Goal

- Enforce the advertised `rowCap` on `query_table_records` and set
  `truncated=true` whenever rows are clamped (rule 1).
- Implement documented `IN (@ids)` expansion for list-valued parameters without
  weakening typed binding or injection safety (rule 2, 3, 4).
- Normalize error codes so callers can distinguish invalid statements, policy
  rejection, missing objects, conversion failures, and transport failures
  (rule 5).
- Stop reporting `confidence:"high"` on DatabaseQuery failures without changing
  other modules' default behavior (rule 6).
- Keep `AspNetIntelligence` compiling and behavior-equivalent (rule 7).
- Add positive, negative, injection, and regression coverage (rule 8).

## Changes

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Query/TableQueryResultDto.cs` — Modify
**Why (rule 1):** The result DTO must carry truncation so the envelope can agree.
**Contract impact:** Additive property and optional `Ok` parameter.
**Done when:** `bool Truncated { get; init; }` exists and
`Ok(..., bool truncated = false)` sets it (verified `TableQueryResultDto.cs:3-22`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Sql/DataQueryReader.cs` — Modify
**Why (rule 1, 5):** Enforce the cap in the read loop and classify failures.
**Contract impact:** Same interface; behavior changes for large result sets and
error codes.
**Done when:**
- `QueryCoreAsync` reads at most `rowCap` rows; it peeks one extra row to detect
  overflow, sets `truncated=true`, and never returns more than `rowCap` rows
  (verified `DataQueryReader.cs:74,90-103`).
- `TableQueryResultDto.Ok(...)` receives the truncation flag.
- `catch (SqlSafetyException ex)` uses `ex.Code` instead of hard-coded
  `"invalid_filter"` (verified `DataQueryReader.cs:41-46`).
- `ClassifySqlErrorNumber` maps:
  - `-2` → `query_timeout`
  - `-1` → `database_unavailable`
  - `207`, `208`, `4104` → `object_not_found`
  - `4145` → `invalid_filter`
  - `245`, `8114`, `8115` → `query_failed`
  - default → `query_failed` (verified `DataQueryReader.cs:127-133`).
- Empty SQL and test-db gate keep their existing codes.

```diff
- public static TableQueryResultDto Ok(..., int rowCap) =>
-     new() { ..., RowCap = rowCap };
+ public static TableQueryResultDto Ok(..., int rowCap, bool truncated = false) =>
+     new() { ..., RowCap = rowCap, Truncated = truncated };
```

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Sql/SqlSafetyGuard.cs` — Modify
**Why (rule 2, 3, 4, 5):** Expand list parameters and classify safety failures.
**Contract impact:** `SqlSafetyException` gains a `Code`; `SqlBindResult.Sql` may
contain expanded placeholders.
**Done when:**
- `SqlSafetyException` has `string Code { get; }` with a default of
  `"invalid_filter"` (verified `SqlSafetyGuard.cs:6-8`).
- Multi-statement → `invalid_statement`; destructive/non-allow-listed keyword →
  `forbidden_by_policy`; empty/nested/empty-list parameter → `invalid_filter`.
- Scalar binding is unchanged (one typed `SqlParameter` per key).
- List values are detected from `JsonElement` arrays or non-string/non-byte
  `IEnumerable`, rejected when empty, and expanded to `@name_0`, `@name_1`, ...
  with a comma-separated replacement token (no extra parentheses).
- The SQL rewriter copies `'...'`, `"..."`, `[...]`, `-- ...`, and `/* ... */`
  regions verbatim and replaces only bare `@identifier` tokens outside them.
- An injection payload remains a literal parameter value.

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Capabilities/DatabaseQueryCapabilities.cs` — Modify
**Why (rule 1, 5, 6):** Surface truncation and choose failure confidence.
**Contract impact:** `ToolResult.Truncated` and `Confidence` change on
`query_table_records`; migration failure confidence also changes.
**Done when:**
- `QueryTableRecords` passes `truncated: result.Truncated` to `ToolResult.Ok`
  (verified `DatabaseQueryCapabilities.cs:79-88`).
- Failure confidence:
  - `invalid_filter`, `invalid_statement`, `forbidden_by_policy`,
    `test_database_not_confirmed` → `"medium"`
  - `database_unavailable`, `query_timeout`, `query_failed`,
    `object_not_found`, unknown → `"low"`
- `ListMigrations` uses `"medium"` for invalid state/offset and `not_configured`,
  `"low"` for `database_unavailable`/SQL failure.

### `src/AgentSession.MCP.Core/Tooling/ToolResult.cs` — Modify
**Why (rule 6):** Failure confidence must be selectable without changing other
modules.
**Contract impact:** Additive optional parameter; default remains `"high"`.
**Done when:** `Fail(string code, string message, string source, string confidence = "high")`
sets `Confidence` (verified `ToolResult.cs:44-45`).

### `src/AgentSession.MCP.Core/Tooling/ErrorCodes.cs` — Modify
**Why (rule 5):** Add the new taxonomy codes.
**Contract impact:** Additive constants only.
**Done when:** `InvalidStatement = "invalid_statement"`,
`ForbiddenByPolicy = "forbidden_by_policy"`,
`ObjectNotFound = "object_not_found"` exist alongside the current codes (verified
`ErrorCodes.cs:4-18`).

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/DatabaseQueryTools.cs` — Modify
**Why (rule 1, 3):** The surviving description must state the now-true behavior.
**Contract impact:** Documentation-only.
**Done when:** The `query_table_records` description states that list parameters
expand for `IN`, that the configured row cap is enforced, and that
`truncated=true` means more rows existed (verified `DatabaseQueryTools.cs:23-27`).

### `tests/AgentSession.MCP.AspNetIntelligence.Tests/SqlSafetyGuardTests.cs` — Modify
**Why (rule 2, 3, 4, 8):** Lock expansion and safety behavior.
**Done when:** Tests cover:
- `IN (@ids)` with `[3,4]` → SQL contains `@ids_0, @ids_1` and two parameters
- a placeholder used twice is expanded twice
- a placeholder inside `'...'`, `-- ...`, and `/* ... */` is not rewritten
- empty list → `SqlSafetyException` with `invalid_filter`
- nested array/object → `SqlSafetyException` with `invalid_filter`
- multi-statement → `invalid_statement`
- destructive command → `forbidden_by_policy`
- existing injection/typed-binding tests still pass.

### `tests/AgentSession.MCP.AspNetIntelligence.Tests/DataQueryReaderTests.cs` — Modify
**Why (rule 1, 5, 8):** Update expected codes and add statement coverage.
**Done when:**
- destructive SQL expects `forbidden_by_policy`
- multi-statement expects `invalid_statement`
- `ClassifySqlErrorNumber` theory expects:
  `207/208/4104 → object_not_found`, `4145 → invalid_filter`,
  `245 → query_failed`, `-2 → query_timeout`, `-1 → database_unavailable`
- existing no-connection/null/empty tests still pass.

### `tests/AgentSession.MCP.AspNetIntelligence.Tests/DatabaseQueryModuleTests.cs` — Modify
**Why (rule 6, 8):** Lock failure confidence without a database.
**Done when:** A fake `IDataQueryReader` returning
`TableQueryResultDto.Fail("query_failed", "...")` produces a `ToolResult` with
`Confidence == "low"`; validation/policy failures produce `"medium"`.

### `docs/consumer-connection-guide.md` — Modify
**Why (rule 1):** Document the enforcement contract.
**Done when:** The `Sql__DataQueryMaxRows` row notes that the cap is enforced and
`truncated=true` signals clamping.

## Ordered steps

### Phase 0 — Preflight
- [ ] 0.1 Confirm the post-Plan-A surface and that no unrelated edits touch the
  files above.
- [ ] 0.2 Confirm `AspNetIntelligence` does not call `IDataQueryReader` directly
  (it only uses the DatabaseQuery SQL services).

### Phase 1 — Row cap
- [ ] 1.1 Add `Truncated` to `TableQueryResultDto`.
- [ ] 1.2 Enforce the cap in `DataQueryReader.QueryCoreAsync`.
- [ ] 1.3 Map `Truncated` in `DatabaseQueryCapabilities.QueryTableRecords`.

### Phase 2 — IN-list expansion
- [ ] 2.1 Add `Code` to `SqlSafetyException`.
- [ ] 2.2 Implement list detection, empty/nested rejection, and generated
  parameters.
- [ ] 2.3 Implement the literal/comment-aware placeholder rewriter.
- [ ] 2.4 Keep scalar binding unchanged.

### Phase 3 — Error taxonomy and confidence
- [ ] 3.1 Add the new `ErrorCodes`.
- [ ] 3.2 Classify SQL safety failures in the guard.
- [ ] 3.3 Update `ClassifySqlErrorNumber`.
- [ ] 3.4 Add the optional `confidence` parameter to `ToolResult.Fail`.
- [ ] 3.5 Pass confidence from DatabaseQuery capabilities.

### Phase 4 — Docs and tests
- [ ] 4.1 Update the `query_table_records` description and consumer guide.
- [ ] 4.2 Update `DataQueryReaderTests`.
- [ ] 4.3 Add `SqlSafetyGuardTests` coverage.
- [ ] 4.4 Add the confidence test.

### Phase 5 — Validation
- [ ] 5.1 Build the solution.
- [ ] 5.2 Run AspNetIntelligence and Contract tests.
- [ ] 5.3 Live probes: `TOP (500)` → `rowCap` rows + `truncated:true`;
  `IN (@ids)` with `[3,4]` → two rows; injection payload remains literal;
  multi-statement → `invalid_statement`; `DELETE` → `forbidden_by_policy`;
  missing table → `object_not_found`.
- [ ] 5.4 Record results in
  `KnowledgeBase/Plans/database-query-defect-fixes.post-plan-evidence.md`.

## Validation

- `dotnet build AgentMcpHelper.slnx` → 0 errors.
- `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/...` → all pass.
- `dotnet test tests/AgentSession.MCP.ContractTests/...` → all pass.
- Live probes confirm the exact behavior in Phase 5.3.
- No new architecture violations beyond the pre-existing unrelated failures.

## Open decisions

- **`IN` replacement shape:** comma-separated names without extra parentheses,
  because the documented shape is `IN (@ids)`. If a caller writes `IN @ids`
  without parentheses, SQL Server will reject the expanded text; this matches the
  documented contract.
- **207/208/4104 → `object_not_found`:** accepted per the findings recommendation;
  207 is a missing column, grouped with missing-object errors for callers.

## Rollback

- Revert the single PR. The changes are confined to the DatabaseQuery module, the
  shared additive `ToolResult.Fail` parameter, additive `ErrorCodes`, and tests.
- If list expansion is problematic, revert only `SqlSafetyGuard` and its tests;
  row-cap and taxonomy changes are independent.

## References

- `database-query-defect-fixes.pre-plan-evidence.md` — rule inventory, recon log,
  current state, anti-anchoring notes. Read when an implementation decision needs
  its source evidence.
- `database-query-defect-fixes.working-evidence.md` — revision history,
  decisions, rejected alternatives. Read when reviewing why the plan changed.
- `database-query-defect-fixes.post-plan-evidence.md` — build/test/live probe
  results after execution. Read after implementation.
