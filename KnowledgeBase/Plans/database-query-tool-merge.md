---
kind: implementation-plan
status: Proposed
scope: tool-surface
change: database-query-tool-remediation
task: merge-database-query-tools
created_at: 2026-11-06
plan_version: 3
---

# Plan A — Merge database-query tools (5 → 3)

## Goal

- Consolidate the post-Plan-C SQL-only surface from 5 tools to 3:
  - `get_database_info` absorbs `get_service_health`,
    `get_active_database_identity`, and `get_migrations_history_status`.
  - `list_migrations` replaces `list_applied_migrations`, adding a `state`
    filter and bounded paging.
  - `query_table_records` is unchanged.
- `get_database_info` returns identity, reachability, applied migration count, and
  latest applied migration id in one call (rule 1, 4).
- `list_migrations` supports `state=applied|all|pending`, returns count/latest
  metadata, and never fabricates pending migrations (rule 3).
- Preserve every SQL service `AspNetIntelligence` consumes
  (`SqlConnectionResolver`, `SqlCatalogReader`, `SqlOptions`,
  `AddDatabaseQueryModule`) (rule 3).

## Changes

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/DatabaseQueryToolNames.cs` — Modify
**Why (rule 1, 2):** The host manifest must expose only the merged surface.
**Contract impact:** Tool-name constants: 5 → 3.
**Done when:** The constants are `get_database_info`, `list_migrations`, and
`query_table_records`; the other four are gone (verified `DatabaseQueryToolNames.cs:5-9`).

```diff
- public const string GetServiceHealth = "get_service_health";                     // (verified :5)
- public const string GetActiveDatabaseIdentity = "get_active_database_identity";   // (verified :6)
+ public const string GetDatabaseInfo = "get_database_info";
  public const string QueryTableRecords = "query_table_records";                    // (verified :7)
- public const string ListAppliedMigrations = "list_applied_migrations";            // (verified :8)
- public const string GetMigrationsHistoryStatus = "get_migrations_history_status"; // (verified :9)
+ public const string ListMigrations = "list_migrations";
```

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Service/DatabaseInfoDto.cs` — Add
**Why (rule 4):** One response type for the consolidated identity/health/migration
facts.
**Contract impact:** New public DTO.
**Done when:** The record compiles with:
`string? Server`, `string? Catalog`, `bool UsesIntegratedSecurity`,
`bool SqlReachable`, `int? AppliedMigrationCount`,
`string? LatestAppliedMigrationId`, `bool PendingDetectionAvailable`.

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Service/MigrationListDto.cs` — Add
**Why (rule 2, 4):** A bounded migration page needs an explicit shape and a
validated state.
**Contract impact:** New public DTO plus an internal-facing enum.
**Done when:** The file defines:
- `enum MigrationState { Applied, Pending, All }`
- `record MigrationListDto(string State, int TotalCount, int Offset, int Limit,
  IReadOnlyList<string> Items, int AppliedCount, string? LatestAppliedMigrationId,
  bool PendingDetectionAvailable)`

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Service/HealthDto.cs` — Delete
**Why (rule 1):** Absorbed by `DatabaseInfoDto`.
**Contract impact:** Removes the old health DTO.
**Done when:** No reference remains.

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Service/DatabaseIdentityDto.cs` — Delete
**Why (rule 1):** Absorbed by `DatabaseInfoDto`.
**Contract impact:** Removes the old identity DTO.
**Done when:** No reference remains.

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/DataAccess/MigrationHistoryStatusDto.cs` — Delete
**Why (rule 1):** Absorbed by `DatabaseInfoDto`; it only carried identity +
reachability.
**Contract impact:** Removes the thin migration-status DTO.
**Done when:** No reference remains.

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Capabilities/IDatabaseQueryCapabilities.cs` — Modify
**Why (rule 2):** The capability contract must match the 3 tools.
**Contract impact:** Interface shrinks from 5 members to 3.
**Done when:** It declares:
- `Task<ToolResult<DatabaseInfoDto>> GetDatabaseInfo(CancellationToken)`
- `Task<ToolResult<TableQueryResultDto>> QueryTableRecords(...)`
- `Task<ToolResult<MigrationListDto>> ListMigrations(string state, int? offset,
  int? limit, CancellationToken)`
and no legacy member remains (verified `IDatabaseQueryCapabilities.cs:10-18`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Capabilities/DatabaseQueryCapabilities.cs` — Modify
**Why (rule 2, 3):** Implement the consolidated behavior without breaking the SQL
services used elsewhere.
**Contract impact:** Public capability behavior changes; constructor stays
`(SqlConnectionResolver, IDataQueryReader)`.
**Done when:**
- `GetDatabaseInfo`:
  - resolves identity and probes reachability with `CanConnectAsync(5)`
  - on reachable SQL, reads
    `SELECT COUNT_BIG(*) AS AppliedCount, MAX(MigrationId) AS LatestMigrationId FROM [__EFMigrationsHistory]`
  - returns `Ok` even when SQL is down: identity when resolvable,
    `SqlReachable=false`, `AppliedMigrationCount=null`,
    `LatestAppliedMigrationId=null`, warning from the probe
  - returns a warning instead of failing if the migration query fails
  - `PendingDetectionAvailable=false`
- `ListMigrations`:
  - parses `state` case-insensitively to `MigrationState`; invalid → `invalid_filter`
  - `pending` → `not_configured` (no migrations assembly in this module)
  - `all` → applied items + `PendingDetectionAvailable=false` + warning
  - `applied` → applied items
  - applies `offset`/`limit` (default `0`/`100`), clamps `limit` to
    `SqlOptions.MigrationPageMaxRows`
  - returns `TotalCount`, `AppliedCount`, `LatestAppliedMigrationId`
  - unresolved connection → `database_unavailable`
- `QueryTableRecords` stays unchanged (verified `DatabaseQueryCapabilities.cs:44-53`).
- `HistorySql` remains the applied-list query; add a separate count/latest query.

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Configuration/SqlOptions.cs` — Modify
**Why (rule 5):** Bound paging for the migration list.
**Contract impact:** Additive option with a safe default.
**Done when:** `MigrationPageMaxRows` is added with default `100` (verified
`SqlOptions.cs:16-18` for the existing limit style).

### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceSchemaCapabilities.cs` — Modify
**Why (rule 3):** `ListPendingMigrations` calls the removed
`ListAppliedMigrations` capability. The merged contract replaces it, so this
dependent caller must page through `ListMigrations("applied", ...)`.
**Contract impact:** Internal behavior only; pending-migration results are
unchanged.
**Done when:** `ListPendingMigrations` accumulates pages until
`offset >= TotalCount` (or an empty page) and computes pending ids exactly as
before (verified `AspNetIntelligenceSchemaCapabilities.cs:85-97`).

### `src/AgentSession.MCP.Core/Tooling/ErrorCodes.cs` — Modify
**Why (rule 2):** Pending detection is explicitly unavailable, not a generic
failure.
**Contract impact:** Additive error code.
**Done when:** `NotConfigured = "not_configured"` exists (verified
`ErrorCodes.cs:4-17`).

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/DatabaseQueryTools.cs` — Modify
**Why (rule 1, 2):** Replace the 5 tool methods with the 3 merged methods.
**Contract impact:** MCP surface is 3 tools.
**Done when:**
- `GetDatabaseInfo` returns `Task<ToolResult<DatabaseInfoDto>>`
- `ListMigrations(string state = "applied", int? offset = null, int? limit = null, ...)`
  returns `Task<ToolResult<MigrationListDto>>`
- `QueryTableRecords` is unchanged
- descriptions state the actual behavior, including that `pending` is not
  configured and that `get_database_info` never exposes the connection string
- `using ...DataAccess` is removed if unused (verified `DatabaseQueryTools.cs:19-41`).

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/DatabaseQueryModuleRegistrationDescriptor.cs` — Modify
**Why (rule 2):** Registration must match the 3 tools.
**Contract impact:** Capabilities 5 → 3, all read-only.
**Done when:** Only `GetDatabaseInfo`, `QueryTableRecords`, `ListMigrations` are
registered; source tags stay `["mssql-database"]` (verified
`DatabaseQueryModuleRegistrationDescriptor.cs:14-20`).

### `tests/AgentSession.MCP.AspNetIntelligence.Tests/DatabaseQueryModuleTests.cs` — Modify
**Why (rule 2):** Tests must assert the 3-tool surface and merged behavior.
**Contract impact:** Count and method names change.
**Done when:**
- descriptor exposes exactly 3 capabilities with unique ids
- the removed names are absent
- `ToolSurface_ExposesExactly3SurvivingTools` passes
- `ListMigrations("pending")` → `not_configured`
- `ListMigrations("bogus")` → `invalid_filter`
- `GetDatabaseInfo` with no connection → `SqlReachable=false`,
  `AppliedMigrationCount=null`, warning present
- existing `AddDatabaseQueryModule` registration test still passes

### `docs/consumer-connection-guide.md` — Modify
**Why (rule 1):** The host table must describe the surviving tools.
**Contract impact:** Documentation-only.
**Done when:** The Database query host section mentions
`get_database_info`, `list_migrations`, `query_table_records` and the
`Sql__MigrationPageMaxRows` option (verified `consumer-connection-guide.md:96-111`).

## Ordered steps

### Phase 0 — Preflight
- [ ] 0.1 Confirm the post-Plan-C state (5 tools) and that Plan B has not changed
  these files.
- [ ] 0.2 Confirm `AspNetIntelligence` still compiles against the SQL services
  after the merge.

### Phase 1 — Contracts
- [ ] 1.1 Add `DatabaseInfoDto`.
- [ ] 1.2 Add `MigrationListDto` + `MigrationState`.
- [ ] 1.3 Delete `HealthDto`, `DatabaseIdentityDto`, `MigrationHistoryStatusDto`.
- [ ] 1.4 Update `IDatabaseQueryCapabilities` to 3 members.
- [ ] 1.5 Add `MigrationPageMaxRows` to `SqlOptions` and
  `NotConfigured` to `ErrorCodes`.

### Phase 2 — Capability implementation
- [ ] 2.1 Implement `GetDatabaseInfo` (identity + probe + count/latest).
- [ ] 2.2 Implement `ListMigrations` (state validation, paging, pending guard).
- [ ] 2.3 Keep `QueryTableRecords` unchanged.
- [ ] 2.4 Update `AspNetIntelligenceSchemaCapabilities.ListPendingMigrations` to
  page through `ListMigrations("applied", ...)` instead of the removed
  `ListAppliedMigrations`.

### Phase 3 — Host surface
- [ ] 3.1 Update tool-name constants.
- [ ] 3.2 Replace tool methods and descriptions.
- [ ] 3.3 Update the registration descriptor to 3 capabilities.

### Phase 4 — Tests and docs
- [ ] 4.1 Update `DatabaseQueryModuleTests` (count, names, absence, merged
  behavior).
- [ ] 4.2 Update `docs/consumer-connection-guide.md`.
- [ ] 4.3 Run the full reference search for the removed tool names.

### Phase 5 — Validation
- [ ] 5.1 Build the solution.
- [ ] 5.2 Run the AspNetIntelligence and Contract test projects.
- [ ] 5.3 Run a live stdio `tools/list` and confirm 3 tools.
- [ ] 5.4 If the test database is reachable, smoke `get_database_info` and
  `list_migrations` (expect `AppliedMigrationCount:205` and the latest id).
- [ ] 5.5 Record results in
  `KnowledgeBase/Plans/database-query-tool-merge.post-plan-evidence.md`.

## Validation

- `dotnet build AgentMcpHelper.slnx` → 0 errors.
- `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/...` → all pass.
- `dotnet test tests/AgentSession.MCP.ContractTests/...` → all pass.
- `git grep` for `get_service_health`, `get_active_database_identity`,
  `list_applied_migrations`, `get_migrations_history_status` in `src`, `tests`,
  `docs` → no production hits.
- Live `tools/list` → exactly `get_database_info`, `list_migrations`,
  `query_table_records`.
- Live `get_database_info` (test DB reachable) → expected catalog and
  `AppliedMigrationCount:205`.
- Live `list_migrations` with defaults → 100 items, `TotalCount:205`,
  `LatestAppliedMigrationId:"20261022105443_us-129465-1_1"`.

## Open decisions

- **Pending detection:** explicitly `not_configured` until a migrations source is
  configured for this module. Revisit only if a safe source is added.
- **Default migration page size:** 100, matching the existing row cap. Confirm if
  a different default is preferred.

## Rollback

- Revert the single PR. The merge is isolated to the DatabaseQuery host/contracts;
  `AspNetIntelligence`'s SQL services are preserved, so no cross-module rollback
  is needed.
- If only the paging option is problematic, revert `MigrationPageMaxRows` and keep
  the default cap.

## References

- `database-query-tool-merge.pre-plan-evidence.md` — rules, recon log, current
  state, anti-anchoring notes. Read when an implementation decision needs its
  source evidence.
- `database-query-tool-merge.working-evidence.md` — revision history, decisions,
  rejected alternatives. Read when reviewing why the plan changed.
- `database-query-tool-merge.post-plan-evidence.md` — build/test/smoke results
  after execution. Read after implementation.
