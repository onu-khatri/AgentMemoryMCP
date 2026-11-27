# Plan C — Pre-plan evidence

Plan: `KnowledgeBase/Plans/database-query-tool-removal.md`
Created: 2026-11-06
Purpose: inputs gathered before revising Plan C. Read only if an implementation
decision needs its source evidence.

## Numbered rule inventory

| # | Rule | Authority (verified) |
|---|---|---|
| 1 | `AgentSession.MCP.DatabaseQuery` may own only the packages in `DatabaseQueryPackages`; the list is a maximum, so removing packages is allowed and the policy should be kept accurate. | `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs:163-167`, `:268-303` |
| 2 | The DatabaseQuery module may reference only `Core` + its `Contracts`; `AspNetIntelligence` is allowed to reference `DatabaseQuery` and `DatabaseQuery.Contracts`. | `ArchitecturePolicy.cs:66,77-79` |
| 3 | `AspNetIntelligence` actually consumes DatabaseQuery's SQL services: `AddDatabaseQueryModule` and `SqlConnectionResolver`/`ISqlCatalogReader`/`SqlOptions`. Removing those services would break it. | `AspNetIntelligenceServiceCollectionExtensions.cs:13,46`; `AspNetIntelligenceSchemaCapabilities.cs:9-17`; `AspNetIntelligenceServiceCapabilities.cs:8-23`; `AspNetIntelligenceTestingCapabilities.cs:2` |
| 4 | Each host owns its MCP tool surface; tools are not defined in `Protocol`. | `docs/architecture/project-map.md:62-67`; `AiLearning/MCP-CONTRACT.md:1-3` |
| 5 | Capability registration, host scopes, and tests must agree on the tool count and read/write access. | `DatabaseQueryModuleTests.cs:12-30`; `Program.cs:12`; `DatabaseQueryModuleRegistrationDescriptor.cs:13-25` |
| 6 | Tool responses use the shared `ToolResult<T>` envelope with a `source` value; `dab-rest`/`dab-graphql` are DAB-specific source labels. | `ToolResult.cs:3-27`; evidence `mcp-tool-tests/database_query-2026-11-05/requests-responses.md:14-19` |
| 7 | Documentation must describe the actual host configuration; the Database query host table currently advertises DAB settings. | `docs/consumer-connection-guide.md:96-111` |
| 8 | Build uses .NET 10, nullable enabled, implicit usings enabled. | `Directory.Build.props:1-9`; `global.json` |
| 9 | Historical tool evidence is immutable; do not rewrite it to hide removed tools. | `mcp-tool-tests/database_query-2026-11-05/findings.md:104-156` |
| 10 | Prefer SourceCodeAnalysis MCP tools for structural questions, falling back to filesystem tools when the MCP server is unavailable. | `AGENTS.md` |

## Recon log (seed → question → hits → opened evidence)

| Seed | Question | Hits | Opened |
|---|---|---|---|
| Plan C | Which tools are DAB-proxied? | `execute_sql`, `execute_graphql`, `read_entities`, `read_entity` | `DatabaseQueryToolNames.cs:5-14`; `DatabaseQueryTools.cs:38-68` |
| Plan C | Where is the DAB client/options? | `DabRestClient`, `DabOptions` | `DabRestClient.cs:31-79`; `DabOptions.cs:3-22` |
| Plan C | Who else uses DatabaseQuery? | `AspNetIntelligence` references | `AspNetIntelligenceServiceCollectionExtensions.cs:46`; `AspNetIntelligenceSchemaCapabilities.cs:17`; `AspNetIntelligenceServiceCapabilities.cs:17` |
| Plan C | What must not be removed? | `SqlConnectionResolver`, `SqlCatalogReader`, `SqlOptions`, `AddDatabaseQueryModule` | `DatabaseQueryServiceCollectionExtensions.cs:23-52`; `AspNetIntelligenceServiceCollectionExtensions.cs:46` |
| Plan C | What tests assert the surface? | count/unique ids | `DatabaseQueryModuleTests.cs:12-30` |
| Plan C | What docs/config mention DAB? | `Dab__*` | `docs/consumer-connection-guide.md:93,108-111` |
| Plan C | What packages are DAB-only? | `Microsoft.Extensions.Http*` in the module | `AgentSession.MCP.DatabaseQuery.csproj:6-7`; `DatabaseQueryServiceCollectionExtensions.cs:10,55-60` |
| Plan C | Does the architecture policy allow package removal? | allow-list semantics | `ArchitecturePolicy.cs:163-167,298-300` |
| Plan C | Are there appsettings/json DAB settings? | no host appsettings files in `src`/`tests`/`docs` (only generated fixture indexes) | `Get-ChildItem` scan |

## Current-state notes

- The host currently exposes 10 tools (`DatabaseQueryToolNames.cs:5-14`).
- `DatabaseQueryCapabilities` injects `DabRestClient` and implements four DAB-backed methods (`DatabaseQueryCapabilities.cs:12-16,64-96,133-195`).
- The DI extension registers `DabOptions`, `DabRestClient`, and a `dab-rest` HttpClient with the standard resilience handler (`DatabaseQueryServiceCollectionExtensions.cs:24,53-60`).
- The module csproj declares `Microsoft.Extensions.Http` and `Microsoft.Extensions.Http.Resilience` (`AgentSession.MCP.DatabaseQuery.csproj:6-7`).
- The host csproj also declares `Microsoft.Extensions.Http`, but it is a generic host package allowed by `StdioHostPackages`; it is not DAB-specific (`AgentSession.MCP.DatabaseQueryHost.csproj:15`; `ArchitecturePolicy.cs:147-149`).
- `AspNetIntelligence` depends on `AddDatabaseQueryModule` and the SQL services, not DAB (`AspNetIntelligenceServiceCollectionExtensions.cs:46`).
- After Plan C alone, the surviving count is 5: `get_service_health`, `get_active_database_identity`, `query_table_records`, `list_applied_migrations`, `get_migrations_history_status`. Plan A later reduces it to 3.

## Anti-anchoring notes

- Do not delete `SqlConnectionResolver`, `SqlCatalogReader`, `SqlOptions`, or `AddDatabaseQueryModule`; `AspNetIntelligence` depends on them.
- Do not delete the host-level `Microsoft.Extensions.Http` package reflexively; only the module's DAB-only package references are in scope.
- Do not edit historical `mcp-tool-tests` evidence.
- Do not leave the architecture package allow-list stale after removing the module packages.
