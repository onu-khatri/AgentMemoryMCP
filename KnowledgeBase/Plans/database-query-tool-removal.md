---
kind: implementation-plan
status: Proposed
scope: tool-surface
change: database-query-tool-remediation
task: remove-dab-proxy-tools-and-support
created_at: 2026-11-06
plan_version: 3
---

# Plan C — Remove DAB-proxied tools, support, and configuration

## Goal

- Remove every `database_query` tool that only proxies to the DAB server:
  `execute_sql`, `execute_graphql`, `read_entities`, and `read_entity`.
- Remove the documentation tool `query_table_records_examples` after migrating
  its useful content to the surviving `query_table_records` description/docs.
- Remove all DAB support and configuration: `DabRestClient`, `DabOptions`, the
  `dab-rest` HttpClient, DAB DTOs, DAB-only package references, `dab-*` source
  labels, the write scope, and `Dab__*` documentation.
- Keep the shared SQL services (`SqlConnectionResolver`, `SqlCatalogReader`,
  `SqlOptions`, `AddDatabaseQueryModule`) because `AspNetIntelligence` consumes
  them (rule 3).
- After this plan the host exposes 5 SQL-only tools; Plan A later merges them to
  3. Consumers access DAB directly instead of through this MCP host.

## Changes

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/DatabaseQueryToolNames.cs` — Modify

**Why (rule 4, 5):** The host-owned manifest must not advertise removed tools.
**Contract impact:** The public tool-name constants drop from 10 to 5.
**Done when:** The file contains only `get_service_health`,
`get_active_database_identity`, `query_table_records`, `list_applied_migrations`,
and `get_migrations_history_status` (verified `DatabaseQueryToolNames.cs:5-14`).

```diff
- public const string QueryTableRecordsExamples = "query_table_records_examples"; // (verified DatabaseQueryToolNames.cs:8)
- public const string ExecuteGraphql = "execute_graphql";                          // (verified DatabaseQueryToolNames.cs:9)
- public const string ExecuteSql = "execute_sql";                                  // (verified DatabaseQueryToolNames.cs:12)
- public const string ReadEntities = "read_entities";                              // (verified DatabaseQueryToolNames.cs:13)
- public const string ReadEntity = "read_entity";                                  // (verified DatabaseQueryToolNames.cs:14)
```

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/DatabaseQueryTools.cs` — Modify

**Why (rule 4):** Remove `[McpServerTool]` methods for the five removed tools so
they are no longer exposed.
**Contract impact:** The MCP surface drops from 10 to 5 tools.
**Done when:** Only the five surviving methods remain; the class summary no
longer claims GraphQL support; unused `using` directives are removed.

```diff
- [McpServerTool(Name = DatabaseQueryToolNames.QueryTableRecordsExamples, ...)] // (verified DatabaseQueryTools.cs:34-36)
- public ToolResult<QueryExamplesDto> GetQueryTableRecordsExamples() => ...
- [McpServerTool(Name = DatabaseQueryToolNames.ExecuteGraphql, ...)]            // (verified DatabaseQueryTools.cs:38-42)
- public Task<ToolResult<GraphqlResponseDto>> ExecuteGraphql(...) => ...
- [McpServerTool(Name = DatabaseQueryToolNames.ExecuteSql, ...)]                // (verified DatabaseQueryTools.cs:53-56)
- public Task<ToolResult<DabSqlResultDto>> ExecuteSql(...) => ...
- [McpServerTool(Name = DatabaseQueryToolNames.ReadEntities, ...)]              // (verified DatabaseQueryTools.cs:58-62)
- public Task<ToolResult<DabReadResultDto>> ReadEntities(...) => ...
- [McpServerTool(Name = DatabaseQueryToolNames.ReadEntity, ...)]                // (verified DatabaseQueryTools.cs:64-68)
- public Task<ToolResult<DabReadResultDto>> ReadEntity(...) => ...
```

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/DatabaseQueryModuleRegistrationDescriptor.cs` — Modify

**Why (rule 5, 6):** Capability registration and source tags must match the
surviving tools.
**Contract impact:** Descriptor capabilities drop from 10 to 5; only
`mssql-database` remains as a source.
**Done when:** No `CapabilityAccess.Write` entry remains and the source list is
`["mssql-database"]`.

```diff
- Capability(DatabaseQueryToolNames.QueryTableRecordsExamples, CapabilityAccess.Read), // (verified DatabaseQueryModuleRegistrationDescriptor.cs:17)
- Capability(DatabaseQueryToolNames.ExecuteGraphql, CapabilityAccess.Read),           // (verified :18)
- Capability(DatabaseQueryToolNames.ExecuteSql, CapabilityAccess.Write),              // (verified :21)
- Capability(DatabaseQueryToolNames.ReadEntities, CapabilityAccess.Read),             // (verified :22)
- Capability(DatabaseQueryToolNames.ReadEntity, CapabilityAccess.Read),               // (verified :23)
- ["mssql-database", "dab-graphql", "dab-rest"],                                      // (verified :25)
+ ["mssql-database"],
```

### `src/Hosts/AgentSession.MCP.DatabaseQueryHost/Program.cs` — Modify

**Why (rule 5):** No write tool remains, so the write scope must not be granted.
**Contract impact:** Host scopes drop to `mcp:database-query:read`.
**Done when:** `scopes` contains only the read scope (verified `Program.cs:12`).

```diff
- scopes: new HashSet<string>(["mcp:database-query:read", "mcp:database-query:write"], StringComparer.Ordinal), // (verified Program.cs:12)
+ scopes: new HashSet<string>(["mcp:database-query:read"], StringComparer.Ordinal),
```

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Capabilities/IDatabaseQueryCapabilities.cs` — Modify

**Why (rule 3, 4):** Remove the four DAB capability contracts and the examples
contract; keep the SQL capabilities that `AspNetIntelligence` and the host use.
**Contract impact:** Interface shrinks from 10 members to 5.
**Done when:** `ExecuteGraphql`, `ExecuteSql`, `ReadEntities`, `ReadEntity`, and
`GetQueryTableRecordsExamples` are gone; the remaining members compile
(verified `IDatabaseQueryCapabilities.cs:10-31`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Capabilities/DatabaseQueryCapabilities.cs` — Modify

**Why (rule 3, 4):** Remove the DAB implementations and the `DabRestClient`
dependency; keep the identity/health/migration/SQL implementations that survive.
**Contract impact:** Constructor no longer takes `DabRestClient`; the four DAB
methods and the examples method are removed.
**Done when:** The file has no `Dab` using, no `_dabRestClient`, no
`DabHttpException`, no `ToErrorCode`, and no `LooksLikeMutation`; the remaining
five capabilities compile (verified `DatabaseQueryCapabilities.cs:7,12-23,61-96,133-200`).

```diff
- using AgentSession.MCP.DatabaseQuery.Dab; // (verified DatabaseQueryCapabilities.cs:7)
-     IDataQueryReader dataQueryReader,
-     DabRestClient dabRestClient) : IDatabaseQueryCapabilities // (verified :15-16)
-     private readonly DabRestClient _dabRestClient = dabRestClient; // (verified :23)
```

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/DependencyInjection/DatabaseQueryServiceCollectionExtensions.cs` — Modify

**Why (rule 1, 3):** Remove DAB option binding, DAB client registration, and the
`dab-rest` HttpClient while keeping every SQL service registration.
**Contract impact:** `AddDatabaseQueryModule` no longer configures or registers
anything DAB-related; `AspNetIntelligence` still receives the SQL services.
**Done when:** The file has no `Dab` using, no `Microsoft.Extensions.Http.Resilience`
using, no `Configure<DabOptions>`, no `TryAddSingleton<DabRestClient>`, and no
`AddHttpClient("dab-rest", ...)` block (verified
`DatabaseQueryServiceCollectionExtensions.cs:5,10,24,53-60`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/AgentSession.MCP.DatabaseQuery.csproj` — Modify

**Why (rule 1):** The module no longer uses HTTP or resilience handlers.
**Contract impact:** Removes two direct package references; the architecture
package allow-list is a maximum, so removal is permitted.
**Done when:** `Microsoft.Extensions.Http` and
`Microsoft.Extensions.Http.Resilience` are absent (verified
`AgentSession.MCP.DatabaseQuery.csproj:6-7`); the remaining packages are
`Microsoft.Data.SqlClient`, `Microsoft.Extensions.Configuration.Abstractions`,
`Microsoft.Extensions.DependencyInjection.Abstractions`, and
`Microsoft.Extensions.Options.ConfigurationExtensions`.

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Dab/DabRestClient.cs` — Delete

**Why (rule 4, 6):** It is the transport for every removed DAB tool.
**Contract impact:** Removes `DabRestClient`, `DabHttpResult`, and
`DabHttpException`.
**Done when:** The `Dab/` folder is empty/removed and no type from it is
referenced (verified `DabRestClient.cs:10-33,46-79`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Configuration/DabOptions.cs` — Delete

**Why (rule 1):** No DAB endpoint configuration should remain.
**Contract impact:** Removes the `Dab` options section.
**Done when:** No `DabOptions` symbol remains (verified `DabOptions.cs:3-22`).

### DAB-only contract DTOs — Delete

**Why (rule 4):** They exist only for the removed tools.
**Contract impact:** Removes public DTO types.
**Done when:** These files are gone and unreferenced:
- `Contracts/Service/GraphqlResponseDto.cs` (verified `:3`)
- `Contracts/Service/DabReadResultDto.cs` (verified `:4`)
- `Contracts/Service/DabSqlResultDto.cs` (verified `:4`)

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Capabilities/QueryExamples.cs` — Delete

**Why (rule 4, 7):** Documentation exposed as a tool has drifted; migrate its
useful content first, then delete.
**Contract impact:** Removes `QueryExamples.Build`.
**Done when:** The file is gone and `QueryExamples` is no longer referenced
(verified `QueryExamples.cs:10-98`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Service/QueryExamplesDto.cs` — Delete

**Why (rule 4):** Only the removed examples tool uses these DTOs.
**Contract impact:** Removes `QueryExampleDto`, `QueryFieldReferenceDto`,
`QueryGuidanceDto`, `QueryGlossaryDto`, and `QueryExamplesDto`.
**Done when:** The file is gone and unreferenced (verified `QueryExamplesDto.cs:4-35`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Sql/DataQueryReader.cs` — Modify

**Why (rule 4, 7):** Validation hints currently point at the removed examples
tool; they must point at the surviving `query_table_records` description/docs.
**Contract impact:** User-visible hint text changes; behavior is unchanged.
**Done when:** No `query_table_records_examples` reference remains
(verified `DataQueryReader.cs:34,64`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery.Contracts/Query/QueryValidationDto.cs` — Modify

**Why (rule 7):** The XML comment cites the removed tool.
**Contract impact:** Documentation-only.
**Done when:** The comment no longer cites `query_table_records_examples`
(verified `QueryValidationDto.cs:15`).

### `src/Modules/DatabaseQuery/AgentSession.MCP.DatabaseQuery/Configuration/SqlConnectionResolver.cs` — Modify

**Why (rule 7):** The comment says the env var is shared with the DAB SQL MCP;
DAB is no longer part of this host.
**Contract impact:** Documentation-only.
**Done when:** The comment no longer mentions DAB (verified `SqlConnectionResolver.cs:10`).

### `tests/AgentSession.MCP.AspNetIntelligence.Tests/DatabaseQueryModuleTests.cs` — Modify

**Why (rule 5):** Tests must assert the post-plan surface and absence of removed
tools.
**Contract impact:** Count changes from 10 to 5 after Plan C alone.
**Done when:** The descriptor test asserts 5 capabilities (or 3 after Plan A),
unique ids, and absence of the five removed operation ids
(verified `DatabaseQueryModuleTests.cs:12-30`).

### `tests/AgentSession.MCP.AspNetIntelligence.Tests/QueryExamplesTests.cs` — Delete

**Why (rule 5):** The tests cover only the removed examples tool.
**Contract impact:** Removes six tests.
**Done when:** The file is gone and the test project builds (verified
`QueryExamplesTests.cs:10-83`).

### `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs` — Modify

**Why (rule 1):** The package allow-list must reflect the module's actual
package surface.
**Contract impact:** Removes `Microsoft.Extensions.Http` and
`Microsoft.Extensions.Http.Resilience` from `DatabaseQueryPackages` only.
**Done when:** `DatabaseQueryPackages` contains the four remaining packages
(verified `ArchitecturePolicy.cs:163-167`); the host package allow-list is
unchanged (verified `ArchitecturePolicy.cs:147-149`).

### `docs/consumer-connection-guide.md` — Modify

**Why (rule 7):** The guide advertises DAB settings for this host and a removed
GraphQL capability.
**Contract impact:** Documentation-only.
**Done when:** The Database query host table no longer contains `Dab__*`; the
stray `Dab__GraphqlBaseUrl` row in the ASP.NET intelligence section is removed;
`Sql__TestDatabaseConfirmed` no longer says "+ GraphQL"; a note says consumers
call DAB directly (verified `consumer-connection-guide.md:93,107-111`).

## Ordered steps

### Phase 0 — Preflight

- [ ] 0.1 Confirm the working tree state and that Plan A/B have not been applied.
- [ ] 0.2 Re-run the reference inventory for the five tools and DAB symbols.
- [ ] 0.3 Confirm `AspNetIntelligence` depends on the SQL services, not DAB
  (rule 3), before deleting anything under `Dab/`.

### Phase 1 — Migrate documentation before deletion

- [ ] 1.1 Add the `query_table_records` request model, binding rule,
  single-statement rule, and 4–5 real-catalog examples to the tool description
  or `docs/`.
- [ ] 1.2 Fix the known drift: `"Da"` → `"Do"`, allow-list `(none)` rendering,
  and replace `dbo.Users`/`dbo.Orders`/`dbo.Events`.
- [ ] 1.3 State that consumers access DAB directly; this host no longer proxies
  GraphQL/REST entities.

### Phase 2 — Remove tools from the surface and contracts

- [ ] 2.1 Apply the Changes for `DatabaseQueryToolNames.cs`,
  `DatabaseQueryTools.cs`, `IDatabaseQueryCapabilities.cs`, and
  `DatabaseQueryCapabilities.cs`.
- [ ] 2.2 Apply the descriptor and `Program.cs` scope changes.
- [ ] 2.3 Delete the DAB-only DTO files.

### Phase 3 — Remove the examples tool

- [ ] 3.1 Delete `Capabilities/QueryExamples.cs` and
  `Contracts/Service/QueryExamplesDto.cs`.
- [ ] 3.2 Delete `tests/.../QueryExamplesTests.cs`.
- [ ] 3.3 Remove the examples capability from the descriptor (covered in 2.2 if
  the descriptor is edited once).

### Phase 4 — Remove DAB infrastructure and configuration

- [ ] 4.1 Delete `Dab/` and `Configuration/DabOptions.cs`.
- [ ] 4.2 Apply the DI cleanup.
- [ ] 4.3 Remove the two module package references.
- [ ] 4.4 Update `docs/consumer-connection-guide.md` and the two code comments.
- [ ] 4.5 Update `DatabaseQueryPackages` in `ArchitecturePolicy.cs`.
- [ ] 4.6 Search all appsettings/consumer examples for `Dab` and clean them; none
  were found in `src`/`tests`/`docs` on 2026-11-06.

### Phase 5 — Tests and references

- [ ] 5.1 Update `DatabaseQueryModuleTests` (count 5, unique ids, absence of
  removed names).
- [ ] 5.2 Add an absence test for the removed tool methods/constants.
- [ ] 5.3 Update `DataQueryReader`/`QueryValidationDto` hint references.
- [ ] 5.4 Leave `mcp-tool-tests/` historical evidence untouched.

### Phase 6 — Verification

- [ ] 6.1 Build and test commands from `Validation`.
- [ ] 6.2 Repository-wide reference search is clean.
- [ ] 6.3 Live tool list shows 5 SQL-only tools and no DAB dependency.
- [ ] 6.4 Record results in
  `KnowledgeBase/Plans/database-query-tool-removal.post-plan-evidence.md`.

## Validation

- `dotnet build AgentMcpHelper.slnx` → succeeds with no new warnings/errors.
- `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/AgentSession.MCP.AspNetIntelligence.Tests.csproj` → all pass (5-capability descriptor, no examples tests).
- `dotnet test tests/AgentSession.MCP.ArchitectureTests/AgentSession.MCP.ArchitectureTests.csproj` → no package/project violations.
- `dotnet test tests/AgentSession.MCP.ContractTests/AgentSession.MCP.ContractTests.csproj` → unaffected baseline passes.
- Reference search (production paths only) returns no hits for:
  `execute_sql`, `ExecuteSql`, `execute_graphql`, `ExecuteGraphql`,
  `read_entities`, `read_entity`, `ReadEntities`, `ReadEntity`,
  `query_table_records_examples`, `QueryTableRecordsExamples`,
  `DabRestClient`, `DabOptions`, `DabSqlResultDto`, `DabReadResultDto`,
  `GraphqlResponseDto`, `dab-rest`, `dab-graphql`, `Dab__`.
- Live smoke: the host lists exactly `get_service_health`,
  `get_active_database_identity`, `query_table_records`,
  `list_applied_migrations`, `get_migrations_history_status`; starting the host
  does not require DAB.

## Open decisions

- **Guide destination:** tool description + `docs/` (recommended) versus an MCP
  resource. Default to description/docs unless the owner requests a resource.

## Rollback

- Revert the single PR. The removed tools and DAB support are self-contained;
  the surviving SQL services and `AspNetIntelligence` are untouched.
- If only the package cleanup is problematic, restore the two module package
  references and the `DatabaseQueryPackages` entries independently.

## References

- `database-query-tool-removal.pre-plan-evidence.md` — rule inventory, recon
  log, current-state and anti-anchoring notes. Read when an implementation
  decision needs its source evidence.
- `database-query-tool-removal.working-evidence.md` — revision history,
  decisions, rejected alternatives. Read when reviewing why the plan changed.
- `database-query-tool-removal.post-plan-evidence.md` — build/test/reference
  results after execution. Read after implementation.
