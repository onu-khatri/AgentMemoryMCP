# Plan B — Pre-plan evidence

Plan: `KnowledgeBase/Plans/database-query-defect-fixes.md`
Created: 2026-11-06
Purpose: inputs gathered before revising Plan B (post-Plan-A state).

## Numbered rule inventory

| # | Rule | Authority (verified) |
|---|---|---|
| 1 | The advertised row cap must be enforced and `truncated` must agree with the data. | `mcp-tool-tests/database_query-2026-11-05/findings.md:21-23,67-69` |
| 2 | Parameter binding must stay typed and non-concatenated; injection payloads remain literal values. | `SqlSafetyGuard.cs:71-80,143-164`; findings `:59-60,94` |
| 3 | List-valued parameters must expand for `IN` clauses; do not bind an array as `ToString()`. | findings `:25-29,68`; `SqlSafetyGuard.cs:71-80` |
| 4 | SQL rewriting must not touch string literals or comments. | `SqlSafetyGuard.cs:131-136`; existing split/comment logic `:88-129` |
| 5 | Error codes must distinguish invalid statements, policy rejection, missing objects, conversion failures, and transport failures. | findings `:53,73`; `DataQueryReader.cs:127-133`; `ErrorCodes.cs` |
| 6 | Failures must not report `confidence:"high"`; the change must not alter other modules' default behavior. | findings `:51,73`; `ToolResult.cs:11,44-45` |
| 7 | `AspNetIntelligence` must keep compiling; it consumes DatabaseQuery SQL services but not `IDataQueryReader` directly. | `AspNetIntelligenceServiceCollectionExtensions.cs:46`; grep of `QueryTableRecords`/`IDataQueryReader` |
| 8 | Tests must cover positive, negative, injection, and regression paths. | repository test conventions; `DataQueryReaderTests.cs`; `SqlSafetyGuardTests.cs` |
| 9 | Historical evidence is immutable. | `mcp-tool-tests/database_query-2026-11-05/*` |
| 10 | Build uses .NET 10, nullable enabled, implicit usings enabled. | `Directory.Build.props:1-9`; `global.json` |

## Recon log

| Seed | Question | Hits | Opened |
|---|---|---|---|
| Plan B | Where is the row cap computed/applied? | `rowCap` computed, loop unbounded | `DataQueryReader.cs:74,90-103` |
| Plan B | Where does the envelope get `truncated`? | `TableQueryResultDto` has no `Truncated`; capability does not map it | `TableQueryResultDto.cs:3-22`; `DatabaseQueryCapabilities.cs:79-88` |
| Plan B | How are parameters bound? | one `SqlParameter` per key; arrays normalized via raw text | `SqlSafetyGuard.cs:71-80,143-164` |
| Plan B | How are comments/literals handled? | regex strip + statement splitter | `SqlSafetyGuard.cs:88-136` |
| Plan B | Where are SQL errors classified? | `ClassifySqlErrorNumber` | `DataQueryReader.cs:127-133` |
| Plan B | Where is `confidence` set on failure? | `ToolResult.Fail` defaults to `"high"` | `ToolResult.cs:11,44-45` |
| Plan B | Which tests assert current behavior? | destructive → `invalid_filter`; 207/208 → `invalid_filter` | `DataQueryReaderTests.cs:57-67,90-98` |
| Plan B | Is there a live row-cap/IN-list reproduction? | `TOP (150)` → 150 rows; `IN (@ids)` → SQL 245 | `requests-responses.md:137-165,356-363` |
| Plan B | Does another module use `IDataQueryReader`? | no direct use outside DatabaseQuery | grep of `IDataQueryReader` |
| Plan B | Does another module use `ToolResult.Fail`? | yes, all modules; additive optional parameter needed | `ToolResult.cs`; grep `\.Fail(` |

## Current state

- `DataQueryReader.QueryCoreAsync` computes `rowCap` but never uses it; it reads every row. `TableQueryResultDto` has no `Truncated`; the capability never sets `ToolResult.Truncated`.
- `SqlSafetyGuard.ValidateAndBind` creates one `SqlParameter` per dictionary key. An array value flows through `NormalizeValue` and becomes the string `[3,4]`.
- `SqlSafetyException` carries only a message. `DataQueryReader` maps every safety failure to `invalid_filter`.
- `ClassifySqlErrorNumber` maps 207/208/4104/4145 to `invalid_filter`; 245 falls through to `query_failed`.
- `ToolResult<T>.Fail` always emits `Confidence = "high"`.
- The `query_table_records_examples` tool is gone, so the IN-list claim must live in the tool description or docs (currently it is absent).
- Plan A already added migration count/paging; Plan B only needs to verify that metadata, not re-implement it.

## Anti-anchoring notes

- Do not bind list values with `ToString()`; expand to `@name_0`, `@name_1`, ...
- Replace the placeholder with a comma-separated list **without** adding outer parentheses; the SQL already contains `IN (@ids)`, so the result must be `IN (@ids_0, @ids_1)`.
- Do not rewrite `@name` inside `'...'`, `"..."`, `[...]`, `-- ...`, or `/* ... */`.
- Do not change `ToolResult.Fail`'s default confidence; add an optional parameter so other modules keep `"high"` unless they opt in.
- Do not rename or remove existing error codes used by other modules; only add new constants.
- Do not claim pending migration detection; Plan A already made it explicit.
