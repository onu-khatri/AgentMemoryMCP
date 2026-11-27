# Plan C — Post-plan evidence

Plan: `KnowledgeBase/Plans/database-query-tool-removal.md`
Executed: 2026-11-06
Status: implemented

## Summary

Plan C was implemented as written. The host now exposes 5 SQL-only tools and no
DAB client, options, DTOs, package references, source labels, or documentation.

## Build

Command:

```powershell
dotnet build AgentMcpHelper.slnx --nologo
```

Result: **0 errors**. The first attempt failed only because three running MCP
hosts locked their output DLLs (`AgentSession.MCP.DatabaseQueryHost`,
`AgentSession.MCP.AspNetIntelligenceHost`,
`AgentSession.MCP.SourceCodeAnalysisHost`). After stopping those processes, the
rebuild succeeded. The remaining warnings are pre-existing package advisories
(`NU1902`/`NU1903`, `System.Security.Cryptography.Pkcs`) and `NU1510` notices in
the integration test project; none are caused by Plan C.

## Tests

| Project | Result |
|---|---|
| `tests/AgentSession.MCP.AspNetIntelligence.Tests` | **Passed: 60, Failed: 0** |
| `tests/AgentSession.MCP.ContractTests` | **Passed: 9, Failed: 0** |
| `tests/AgentSession.MCP.ArchitectureTests` | **Failed: 5, Passed: 27** — failures are pre-existing and unrelated to Plan C |

Architecture test note: the failures concern
`AgentSession.MCP.SourceCodeAnalysis.Tests` project edges,
`AgentSession.MCP.UnitTests` host references, and host → contracts assembly
edges (`AspNetIntelligenceHost`, `MemoryHost`, `SessionHost`). No DatabaseQuery
package/project violation appears, so Plan C did not introduce an architecture
regression.

New/updated tests:

- `DatabaseQueryModuleTests.RegistrationDescriptor_ExposesExactly5Capabilities`
- `DatabaseQueryModuleTests.RegistrationDescriptor_ExcludesRemovedTools`
- `DatabaseQueryModuleTests.ToolSurface_ExposesExactly5SurvivingTools`

## Reference search

Command (production, tests, docs only; historical evidence excluded):

```powershell
git grep -n -I -E "QueryTableRecordsExamples|GetQueryTableRecordsExamples|QueryExamplesDto|QueryExamples|ExecuteSql|ExecuteGraphql|GraphqlResponseDto|ReadEntities|ReadEntity|DabReadResultDto|DabSqlResultDto|DabRestClient|DabOptions|dab-rest|dab-graphql|Dab__" -- src tests docs
```

Result: **NO_HITS**.

## Live smoke

Started the built host over stdio, sent `initialize` + `notifications/initialized`
+ `tools/list`, and confirmed:

```text
COUNT=5
get_active_database_identity
get_migrations_history_status
get_service_health
list_applied_migrations
query_table_records
```

The host starts without any DAB configuration, and none of the removed tools is
advertised.

## Deviations from the plan

- None in scope. The implementation also removed the two Http package entries
  from `ArchitecturePolicy.DatabaseQueryPackages`, as planned.
- The host-level `Microsoft.Extensions.Http` package was intentionally retained
  (it is a generic host package, not DAB-only).
- Historical `mcp-tool-tests/database_query-2026-11-05/*` evidence was left
  untouched.
