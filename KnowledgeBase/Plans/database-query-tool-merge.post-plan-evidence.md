# Plan A — Post-plan evidence

Plan: `KnowledgeBase/Plans/database-query-tool-merge.md`
Executed: 2026-11-06
Status: implemented

## Summary

Plan A was implemented. The DatabaseQuery host now exposes exactly 3 SQL-only
tools:

- `get_database_info`
- `query_table_records`
- `list_migrations`

`get_service_health`, `get_active_database_identity`,
`get_migrations_history_status`, and `list_applied_migrations` are gone.

## Build

```powershell
dotnet build AgentMcpHelper.slnx --nologo
```

Result: **0 errors**. Remaining warnings are pre-existing package advisories
(`NU1902`/`NU1903`, `System.Security.Cryptography.Pkcs`), `NU1510` notices in the
integration test project, and existing nullable warnings in unrelated code.

## Tests

| Project | Result |
|---|---|
| `tests/AgentSession.MCP.AspNetIntelligence.Tests` | **Passed: 64, Failed: 0** |
| `tests/AgentSession.MCP.ContractTests` | **Passed: 9, Failed: 0** |
| `tests/AgentSession.MCP.ArchitectureTests` | **Failed: 5, Passed: 27** — same pre-existing failures as after Plan C; no DatabaseQuery violation appears |

New/updated tests:

- 3-capability descriptor + unique ids
- merged/removed names excluded
- exactly 3 tool methods
- `get_database_info` unresolved path returns `SqlReachable=false`, null
  count/latest, warning
- `list_migrations("pending")` → `not_configured`
- `list_migrations("bogus")` → `invalid_filter`
- `list_migrations("applied", -1, ...)` → `invalid_filter`

## Dependent module fix

Implementation discovery: `AspNetIntelligenceSchemaCapabilities.ListPendingMigrations`
called the removed `ListAppliedMigrations`. It now pages through
`ListMigrations("applied", offset, 1000, ct)` until `TotalCount` is reached and
computes pending ids exactly as before. The solution builds with no errors.

## Reference search

```powershell
git grep -n -I -E "GetServiceHealth|GetActiveDatabaseIdentity|GetMigrationsHistoryStatus|ListAppliedMigrations|HealthDto|DatabaseIdentityDto|MigrationHistoryStatusDto|get_service_health|get_active_database_identity|get_migrations_history_status|list_applied_migrations" -- src docs
```

Result: **NO_HITS_IN_SRC_DOCS**. (The test file intentionally lists the removed
names in an absence assertion.)

## Live smoke

### Tool list

```text
TOOL_COUNT=3
get_database_info
list_migrations
query_table_records
```

### `get_database_info`

```json
{
  "server": "TLG-PF5R29H7",
  "catalog": "MIDA_loans_2026-09-17",
  "usesIntegratedSecurity": true,
  "sqlReachable": true,
  "appliedMigrationCount": 205,
  "latestAppliedMigrationId": "20261022105443_us-129465-1_1",
  "pendingDetectionAvailable": false
}
```

### `list_migrations` (state=applied, offset=0, limit=2)

```json
{
  "state": "applied",
  "totalCount": 205,
  "offset": 0,
  "limit": 2,
  "items": ["20240421184922_old-migration_1", "20240422084129_US-39759-39831_1"],
  "appliedCount": 205,
  "latestAppliedMigrationId": "20261022105443_us-129465-1_1",
  "pendingDetectionAvailable": false
}
```

## Deviations from the plan

- Added one planned-adjacent change discovered during implementation:
  `AspNetIntelligenceSchemaCapabilities.ListPendingMigrations` now pages through
  the merged migration API. This was required to keep the dependent module
  compiling and behavior-equivalent.
- `pending` remains explicitly `not_configured`; no migrations assembly is
  available in this module.
- Historical `mcp-tool-tests/` evidence was left untouched.
