# Plan A — Pre-plan evidence

Plan: `KnowledgeBase/Plans/database-query-tool-merge.md`
Created: 2026-11-06
Purpose: inputs gathered before revising Plan A (post-Plan-C state).

## Numbered rule inventory

| # | Rule | Authority (verified) |
|---|---|---|
| 1 | Each host owns its MCP tool surface; tools are not defined in `Protocol`. | `docs/architecture/project-map.md:62-67`; `AiLearning/MCP-CONTRACT.md:1-3` |
| 2 | Capability registration, host scopes, and tests must agree on the tool count and access. | `DatabaseQueryModuleTests.cs`; `Program.cs:12`; `DatabaseQueryModuleRegistrationDescriptor.cs:13-23` |
| 3 | The DatabaseQuery module may reference only `Core` + its `Contracts`; `AspNetIntelligence` consumes `DatabaseQuery`'s SQL services. Do not break those services. | `ArchitecturePolicy.cs:66,77-79`; `AspNetIntelligenceServiceCollectionExtensions.cs:46` |
| 4 | Tool responses use the shared `ToolResult<T>` envelope; `source` identifies the origin. | `ToolResult.cs:3-27` |
| 5 | Configuration is bound from `SqlOptions`; additive options keep defaults safe. | `DatabaseQueryServiceCollectionExtensions.cs:23`; `SqlOptions.cs:3-28` |
| 6 | MCP tool arguments should bind reliably; the existing `CaseInsensitiveEnumConverter` is present but not used by any tool today. Prefer a validated string at the tool/capability boundary over an unproven enum wire binding. | `CaseInsensitiveEnumConverter.cs:11-42`; `DatabaseQueryTools.cs` |
| 7 | Historical tool evidence is immutable. | `mcp-tool-tests/database_query-2026-11-05/*` |
| 8 | Build uses .NET 10, nullable enabled, implicit usings enabled. | `Directory.Build.props:1-9`; `global.json` |

## Recon log

| Seed | Question | Hits | Opened |
|---|---|---|---|
| Plan A | What is the post-Plan-C surface? | 5 tools | `DatabaseQueryToolNames.cs:5-9`; `DatabaseQueryTools.cs:19-41` |
| Plan A | Which capabilities/DTOs merge? | health + identity + migration status | `IDatabaseQueryCapabilities.cs`; `HealthDto.cs`; `DatabaseIdentityDto.cs`; `MigrationHistoryStatusDto.cs` |
| Plan A | How is migration history read? | `HistorySql` in capabilities | `DatabaseQueryCapabilities.cs:19,98-131` |
| Plan A | What does the live DB contain? | 205 applied ids; latest `20261022105443_us-129465-1_1` | `mcp-tool-tests/database_query-2026-11-05/requests-responses.md:307-313` |
| Plan A | Is pending detection possible here? | No migrations assembly in DatabaseQuery; `MigrationScanner` lives in AspNetIntelligence | `AspNetIntelligence/Ef/MigrationScanner.cs`; `ArchitecturePolicy.cs:77-79` |
| Plan A | Does AspNetIntelligence use the merged capabilities? | Only SQL services (`SqlConnectionResolver`, `ISqlCatalogReader`, `SqlOptions`), not the host tools | `AspNetIntelligenceServiceCollectionExtensions.cs:46`; `AspNetIntelligenceSchemaCapabilities.cs:17` |
| Plan A | What tests assert the surface? | count/unique ids, tool methods | `DatabaseQueryModuleTests.cs` |
| Plan A | Where are tool names documented? | consumer guide host table | `docs/consumer-connection-guide.md:96-111` |

## Current state (post-Plan-C)

- 5 tools: `get_service_health`, `get_active_database_identity`,
  `query_table_records`, `list_applied_migrations`,
  `get_migrations_history_status`.
- `DatabaseQueryCapabilities` directly reads `__EFMigrationsHistory` with
  `HistorySql` and returns a list of ids.
- Health and identity are separate calls; migration status returns only
  identity + reachability.
- `AspNetIntelligence` still calls `AddDatabaseQueryModule` and consumes the SQL
  services; any merge must preserve those services.
- No migrations assembly is available to DatabaseQuery, so pending detection
  cannot be computed here without a false claim.

## Anti-anchoring notes

- Do not reference `AspNetIntelligence`'s `MigrationScanner` from DatabaseQuery;
  it would violate the module reference matrix.
- Do not return `AppliedMigrationCount = 0` when the database is unreachable;
  use `null` and a warning.
- Do not claim `PendingDetectionAvailable = true` without a migrations source.
- Do not remove `get_service_health`/identity behavior; it must move into
  `get_database_info`.
- Do not change `AddDatabaseQueryModule` in a way that removes services
  `AspNetIntelligence` needs.
