# Plan A — Working evidence

Plan: `KnowledgeBase/Plans/database-query-tool-merge.md`
Purpose: revision history and design decisions. Read only when reviewing why the
plan changed.

## Revision history

| Version | Date | Change |
|---|---|---|
| 1 | 2026-11-06 | Initial merge plan (10 → 5). |
| 2 | 2026-11-06 | Reduced to a SQL-only target after DAB tools were marked for removal. |
| 3 | 2026-11-06 | Rewritten for the post-Plan-C state (5 → 3), with verified evidence, explicit unresolved-DB semantics, and a string-validated `state` argument. |
| 4 | 2026-11-06 | Implementation discovery: `AspNetIntelligenceSchemaCapabilities.ListPendingMigrations` consumed `ListAppliedMigrations`. The plan now includes paging through `ListMigrations` to keep the dependent module compiling and correct. |

## Decisions

- **Target tools:** `get_database_info`, `list_migrations`,
  `query_table_records`.
- **`get_database_info` shape:**
  `Server`, `Catalog`, `UsesIntegratedSecurity`, `SqlReachable`,
  `AppliedMigrationCount` (`int?`), `LatestAppliedMigrationId`, and
  `PendingDetectionAvailable`.
- **Unreachable database is not a failure:** return identity (when resolvable),
  `SqlReachable=false`, null count/latest, and a warning. This preserves the
  informational purpose of the old health/identity tools.
- **`list_migrations` state is validated as a string** (`applied`, `all`,
  `pending`) and mapped to a `MigrationState` enum internally. The unused
  `CaseInsensitiveEnumConverter` was not relied on for tool-argument binding.
- **Pending is explicit:** `pending` returns `not_configured` because no
  migrations assembly is configured in this module. `all` returns applied
  entries plus `PendingDetectionAvailable=false` and a warning.
- **Paging is bounded:** default `offset=0`, `limit=100`, clamped by a new
  `SqlOptions.MigrationPageMaxRows` (default 100, max 1000).
- **Old DTOs are deleted:** `HealthDto`, `DatabaseIdentityDto`, and
  `MigrationHistoryStatusDto` have no remaining consumers.
- **Compatibility:** `AddDatabaseQueryModule`, `SqlConnectionResolver`,
  `SqlCatalogReader`, and `SqlOptions` remain because `AspNetIntelligence`
  depends on them.

## Rejected alternatives

| Alternative | Why rejected |
|---|---|
| Keep the 5 tools and only improve content | The user asked for the merge; the duplicates add no capability. |
| Use `MigrationState` directly as the MCP tool parameter | The enum wire binding is unproven here; a validated string is safer and still typed inside the capability. |
| Infer pending migrations by comparing names to a hard-coded list | It would be fabricated and stale. |
| Return `database_unavailable` from `get_database_info` when SQL is down | Health information is still useful; the old health tool returned reachability without failing. |
| Add a dependency on `AspNetIntelligence` for `MigrationScanner` | Violates the module reference matrix. |
