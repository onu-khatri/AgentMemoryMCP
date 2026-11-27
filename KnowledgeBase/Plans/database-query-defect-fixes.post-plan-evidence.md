# Plan B — Post-plan evidence

Plan: `KnowledgeBase/Plans/database-query-defect-fixes.md`
Executed: 2026-11-06
Status: implemented

## Plan review

Decision: **Approved** (`status: Approved`,
`approved_by: automated-plan-review-approval`).

Review result: requirements, architecture boundaries, security/injection safety,
error taxonomy, confidence policy, tests, and live validation were all covered by
current evidence; no material ambiguity remained.

## Build

```powershell
dotnet build AgentMcpHelper.slnx --nologo
```

Result: **0 errors**. Remaining warnings are pre-existing package advisories and
existing nullable warnings in unrelated code.

## Tests

| Project | Result |
|---|---|
| `tests/AgentSession.MCP.AspNetIntelligence.Tests` | **Passed: 81, Failed: 0** |
| `tests/AgentSession.MCP.ContractTests` | **Passed: 9, Failed: 0** |
| `tests/AgentSession.MCP.ArchitectureTests` | **Failed: 5, Passed: 27** — same pre-existing unrelated failures; no DatabaseQuery violation |

New coverage includes:
- row-cap/truncation DTO contract
- IN-list expansion (single, repeated, empty, nested)
- placeholder rewrite safety in strings, brackets, line comments, block comments,
  and nested block comments
- injection payload remains a literal value
- `invalid_statement`, `forbidden_by_policy`, `object_not_found`,
  `invalid_filter`, `query_failed` mapping
- failure confidence (`medium` for validation/policy, `low` for
  transport/object failures)

## Live probes

| Probe | Result |
|---|---|
| `SELECT TOP (500) [Id] FROM loan.B_Loan` | `rows=100`, `rowCap=100`, `truncated=true` |
| `WHERE Id IN (@ids)` with `{"ids":[3,4]}` | `rows=2`, ids `3,4` |
| `SELECT @p AS echoed` with `'; DROP TABLE loan.B_Loan --` | echoed literally |
| `SELECT 1; SELECT 2` | `invalid_statement` / `medium` |
| `DELETE FROM ...` | `forbidden_by_policy` / `medium` |
| Missing table | `object_not_found` / `low` |

## Code review notes

- Found and fixed one edge case during review: nested T-SQL block comments
  (`/* outer /* inner */ @ids */`) are now copied with depth tracking so a
  placeholder inside the outer comment is not rewritten.
- The rewrite scanner handles single quotes, double quotes, bracket identifiers,
  line comments, and nested block comments; injection and typed binding remain
  intact.
- `ToolResult.Fail` gained an optional `confidence` parameter with the previous
  `"high"` default, so other modules are unaffected.
- Error-code additions are additive; existing consumers are untouched.

## Deviations from the plan

- None in scope beyond the nested-block-comment robustness fix discovered during
  code review.
- Historical `mcp-tool-tests/` evidence was left untouched.
