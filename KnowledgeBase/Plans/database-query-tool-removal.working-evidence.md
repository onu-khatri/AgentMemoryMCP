# Plan C — Working evidence

Plan: `KnowledgeBase/Plans/database-query-tool-removal.md`
Purpose: revision history and decisions. Read only when reviewing why the plan
changed.

## Revision history

| Version | Date | Change |
|---|---|---|
| 1 | 2026-11-06 | Initial removal plan: `execute_sql` + `query_table_records_examples`, then merged into a 5-tool surface. |
| 2 | 2026-11-06 | Extended to remove all DAB-proxied tools (`execute_graphql`, `read_entities`, `read_entity`) and all DAB support/config; final surface 3 SQL-only tools. |
| 3 | 2026-11-06 | Restructured to the implementation-plan template; added verified file:line evidence and companion files; recorded the `AspNetIntelligence` dependency constraint and package/policy cleanup. |

## Decisions

- **Consumers call DAB directly.** The MCP host no longer proxies GraphQL or DAB
  REST entities. This removes the double-encoded payload, `nextLink`, and
  `read_entity` envelope defects by deletion rather than repair.
- **Keep the shared SQL services.** `SqlConnectionResolver`, `SqlCatalogReader`,
  `SqlOptions`, and `AddDatabaseQueryModule` stay because `AspNetIntelligence`
  depends on them (rule 3).
- **Remove module DAB packages, keep the host HTTP package.**
  `Microsoft.Extensions.Http` and `Microsoft.Extensions.Http.Resilience` are
  DAB-only in the module. The host's `Microsoft.Extensions.Http` is generic and
  remains.
- **Keep the architecture policy truthful.** Remove the two Http package entries
  from `DatabaseQueryPackages` after the csproj cleanup.
- **After Plan C the host has 5 tools.** Plan A later merges the four
  identity/migration tools into two, leaving 3.
- **Historical evidence is immutable.** `mcp-tool-tests/` keeps the old tool
  names and observations.

## Rejected alternatives

| Alternative | Why rejected |
|---|---|
| Keep `execute_graphql` and fix the payload | The user wants direct DAB access; proxying adds no value and retains DAB config. |
| Keep `read_entities`/`read_entity` and fix envelopes | Same reason; direct DAB access removes the need entirely. |
| Remove `AddDatabaseQueryModule` from AspNetIntelligence | It would break schema/service capabilities that consume the SQL services. |
| Delete the host's `Microsoft.Extensions.Http` package | Not DAB-specific; package ownership is allowed for the host role. |
| Leave `DatabaseQueryPackages` unchanged | It would advertise package support that no longer exists in the module. |
| Update historical test evidence | Evidence must remain an honest record of pre-removal behavior. |

## Deferred decisions

- Whether to add an MCP resource for the `query_table_records` guide. The plan
  prefers tool description/docs and treats resources as optional.
- Whether `PendingDetectionAvailable` and a migrations assembly are needed. That
  belongs to Plan A, not Plan C.
