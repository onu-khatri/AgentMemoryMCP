# Plan A — Post-plan evidence

Plan: `KnowledgeBase/Plans/aspnet-intel-tool-merge.md`
Executed: 2026-11-06
Status: implemented

## Plan review

Decision: **Approved** (`status: Approved`,
`approved_by: automated-plan-review-approval`).

Review changes before approval:
- Renamed the new migration result to `MigrationPageDto` to avoid a type-name collision
  with `DatabaseQuery.Contracts.Service.MigrationListDto`.
- Pinned the exact `ExecuteApi` and `GenerateReport` signatures.

## Build

```powershell
dotnet build AgentMcpHelper.slnx --nologo
```

Result: **0 errors**.

## Tests

| Project | Result |
|---|---|
| `tests/AgentSession.MCP.AspNetIntelligence.Tests` | **Passed: 91, Failed: 0** |
| `tests/AgentSession.MCP.ContractTests` | **Passed: 9, Failed: 0** |

New coverage:
- final 17-tool descriptor and MCP surface
- 18 merged-away names absent
- `execute_api` dry-run, DELETE policy, and preview shape
- `generate_report` bug and endpoint-scenario Markdown
- `get_snapshot_info` identity and counts on a fixture snapshot
- `search_api_endpoints` dispatch by operationId, method+route, patterns, and query
- fingerprint invalidation count

## Live manifest

Started `AgentSession.MCP.AspNetIntelligenceHost` with
`TargetApp:SolutionRoot=C:\Git\MIDALoans` and the shared SQL environment.

`tools/list` → **17 tools**:

`compare_schema_sources`, `diff_openapi_runtime_routes`, `docker_logs`, `docker_ps`,
`execute_api`, `generate_report`, `get_openapi_schema`, `get_server_info`,
`get_snapshot_info`, `get_snapshot_table_schema`, `list_dbcontexts`, `list_migrations`,
`list_openapi_documents`, `refresh_discovery_catalog`, `search_api_endpoints`,
`search_ef_entities`, `validate_response_status`.

## Live behavior

| Probe | Result |
|---|---|
| `get_snapshot_info` | success; 698 tables, 10025 columns, `sha256:7ccb039a01aaa81d` |
| `list_migrations(state=pending, limit=5)` | success; total 2, items `20261104165535_us-116152-1_1`, `LibDbContextModelSnapshot` (pollution fixed in Plan B) |
| `get_server_info` | success; 6 modules, `sqlReachable=true` |
| `execute_api(dryRun=true)` | `mode=preview`, `dryRun=true`, `baseUrlConfigured=true` |
| `execute_api(DELETE)` | `not_authorized` before dispatch (code renamed in Plan B) |
| `generate_report(kind=endpoint_scenarios)` | Markdown with an `Expected status` column |

## Search dispatch

The live Swagger path timed out against the target environment. Dispatch is covered by
`ApiSearchDispatchTests` using a fake Swagger document:
- operationId → one match
- method + route → one match
- wildcard pattern → one match
- free-text query → one match
- unknown operationId → empty list, no error

## Documentation

Updated `wiki/AspNetIntelligence` service, diagnostics, API, test, migration, snapshot,
EF, drift, overview, and README pages to the 17-tool surface.

## Confidence

- **Surface and merge behavior: high** — build, 91 module tests, 9 contract tests, and
  the live 17-tool manifest all agree.
- **Live Swagger network path: medium** — the target Swagger call timed out; dispatch
  logic is unit-tested with a fake document, but the remote document was not re-probed.
- **Migration pending correctness: medium** — the merged tool works, but the known
  snapshot-class pollution remains until Plan B.

## Deviations

- Live `search_api_endpoints` against the target Swagger endpoint could not complete
  within the probe timeout; replaced with deterministic fake-document tests.
