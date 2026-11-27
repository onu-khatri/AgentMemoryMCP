---
kind: implementation-plan
status: Approved
scope: tool-surface
change: aspnet-intel-tool-remediation
task: merge-aspnet-intel-tools
created_at: 2026-11-06
plan_version: 1
sequence: 2
approved_by: automated-plan-review-approval
approved_at: 2026-11-06
approval_notes: "Review passed after clarifying the MigrationPageDto name collision and exact merged signatures. The 31->17 count, host/contracts/tests/wiki impacts, dispatch precedence, and write-policy gates are evidence-backed."
---

# Plan A — Merge aspnet_intel tools (31 → 17)

## Goal

- Consolidate 18 duplicate tools into four new tools plus three existing merge targets:
  - `get_snapshot_info` (new) absorbs `get_snapshot_status`,
    `get_snapshot_summary`, `get_snapshot_fingerprint`, and
    `list_model_snapshots`.
  - `get_server_info` (new) absorbs `get_mcp_capabilities`,
    `get_agent_environment_warnings`, and `get_security_policy_summary`.
  - `refresh_discovery_catalog` (existing target) absorbs
    `get_discovery_fingerprints` and `invalidate_metadata_cache`.
  - `search_api_endpoints` (existing target) absorbs `get_api_endpoint_details`
    and `resolve_endpoint_pattern`.
  - `execute_api` (new) absorbs `build_api_request_preview`,
    `execute_api_readonly`, and `execute_api_mutation`.
  - `generate_report` (new) absorbs `generate_bug_report`,
    `generate_schema_inventory_report`, and `generate_endpoint_test_scenarios`.
  - `list_migrations` (existing target) absorbs `list_pending_migrations`.
- Leave the four Plan C removals out of scope; Plan C has already removed them.
- End this plan with exactly **17 tools**: 13 retained names + 4 new names.

## Source evidence

- `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md` — Merge table, per-tool action
  list, and "Four tools, one implementation" cross-cutting defect.
- `mcp-tool-tests/aspnet_intel-2026-11-05/requests-responses.md` — tools 1–3, 4–6,
  8–9, 11–12, 13–18, 21–23, 25–32, 35–36.

## Sequence

This plan starts from the 31-tool surface produced by Plan C and ends at 17 tools.
Plan B then fixes correctness on that final surface.

## Final surface (17)

Retained names (13):
`list_openapi_documents`, `search_api_endpoints`, `get_openapi_schema`,
`diff_openapi_runtime_routes`, `list_dbcontexts`, `search_ef_entities`,
`get_snapshot_table_schema`, `list_migrations`, `compare_schema_sources`,
`docker_ps`, `docker_logs`, `validate_response_status`, `refresh_discovery_catalog`.

New consolidated names (4):
`get_snapshot_info`, `get_server_info`, `execute_api`, `generate_report`.

Removed in this plan (18):
`get_snapshot_status`, `get_snapshot_summary`, `get_snapshot_fingerprint`,
`list_model_snapshots`, `get_mcp_capabilities`, `get_agent_environment_warnings`,
`get_security_policy_summary`, `get_discovery_fingerprints`,
`invalidate_metadata_cache`, `get_api_endpoint_details`, `resolve_endpoint_pattern`,
`build_api_request_preview`, `execute_api_readonly`, `execute_api_mutation`,
`generate_bug_report`, `generate_schema_inventory_report`,
`generate_endpoint_test_scenarios`, `list_pending_migrations`.

## Changes

### Contracts — add

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/DataAccess/SnapshotOverviewDto.cs` — Add
**Why:** One response for "what snapshot is loaded and what does it contain?".
**Done when:** The record contains:
`bool Found`, `string Name`, `string Assembly`, `string Context`,
`string? Fingerprint`, `int Schemas`, `int Tables`, `int Columns`,
`int ForeignKeys`, `int Indexes`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Service/ServerInfoDto.cs` — Add
**Why:** One response for capabilities, environment warnings, and security policy.
**Done when:** The record contains:
`string Name`, `string Version`, `IReadOnlyList<string> Modules`,
`EnvironmentWarningsDto Environment`, `SecurityPolicyDto SecurityPolicy`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/DataAccess/DiscoveryRefreshResultDto.cs` — Add
**Why:** The refresh operation must report invalidation and the resulting fingerprints.
**Done when:** The record contains:
`string Scope`, `int Invalidated`, `IReadOnlyList<FingerprintEntryDto> Sources`,
`DateTimeOffset RefreshedAtUtc`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Relational/MigrationPageDto.cs` — Add
**Why:** `list_migrations` must return a single shape for `applied`, `pending`, and
`all`.
**Done when:** The file defines:
- `enum MigrationState { Applied, Pending, All }`
- `record MigrationPageDto(string State, int TotalCount, IReadOnlyList<MigrationInfo>
  Items, bool PendingDetectionAvailable)`

Use `MigrationPageDto`, not `MigrationListDto`, to avoid a type-name collision with
`AgentSession.MCP.DatabaseQuery.Contracts.Service.MigrationListDto`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Testing/ApiExecutionResultDto.cs` — Add
**Why:** `execute_api` covers preview, read-only, and mutation in one result.
**Done when:** The record contains:
`string Mode`, `bool DryRun`, `string Method`, `string Route`,
`int? StatusCode`, `string? Body`, `bool Truncated`, `long? ElapsedMs`,
`IReadOnlyDictionary<string, string>? ResponseHeaders`, `bool BaseUrlConfigured`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Testing/ReportKind.cs` — Add
**Why:** `generate_report` needs a closed set of report kinds.
**Done when:** `enum ReportKind { Bug, SchemaInventory, EndpointScenarios }` exists.

### Contracts — modify interfaces

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Capabilities/IAspNetIntelligenceSchemaCapabilities.cs` — Modify
**Done when:**
- Replace the four snapshot methods with
  `Task<ToolResult<SnapshotOverviewDto>> GetSnapshotInfo(CancellationToken)`.
- Replace `ListMigrations()` and `ListPendingMigrations(...)` with
  `Task<ToolResult<MigrationPageDto>> ListMigrations(string state, int offset,
  int limit, CancellationToken)`.
- Keep `SearchEfEntities`, `GetSnapshotTableSchema`, `ListDbContexts`, and
  `CompareSchemaSources`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Capabilities/IAspNetIntelligenceServiceCapabilities.cs` — Modify
**Done when:**
- Add `Task<ToolResult<ServerInfoDto>> GetServerInfo(CancellationToken)`.
- Change `RefreshDiscoveryCatalog` to
  `Task<ToolResult<DiscoveryRefreshResultDto>> RefreshDiscoveryCatalog(string scope,
  CancellationToken)`.
- Remove `GetMcpCapabilities`, `GetAgentEnvironmentWarnings`,
  `GetSecurityPolicySummary`, `GetDiscoveryFingerprints`, and
  `InvalidateMetadataCache`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Capabilities/IAspNetIntelligenceApiCapabilities.cs` — Modify
**Done when:**
- `SearchApiEndpoints` accepts:
  `string? query`, `IReadOnlyList<string>? methods`, `string? tag`,
  `string? controller`, `string? operationId`, `string? route`,
  `string? document`, `string? patterns`, `int pageSize`, `int page`,
  `CancellationToken`.
- `GetApiEndpointDetails` and `ResolveEndpointPattern` are removed.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Capabilities/IAspNetIntelligenceTestingCapabilities.cs` — Modify
**Done when:**
- Add:
  `Task<ToolResult<ApiExecutionResultDto>> ExecuteApi(string method, string route,
  string? body, string? bearerToken, Dictionary<string, string>? headers,
  Dictionary<string, string>? cookies, bool dryRun, CancellationToken)`.
- Add:
  `ToolResult<string> GenerateReport(ReportKind kind,
  IReadOnlyList<BugFindingDto>? findings = null, string? method = null,
  string? route = null, IReadOnlyList<string>? requiredParameters = null)`.
- Remove `BuildApiRequestPreview`, `ExecuteApiReadonly`, `ExecuteApiMutation`,
  `GenerateBugReport`, `GenerateSchemaInventoryReport`, and
  `GenerateEndpointTestScenarios`.

### Module implementations

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceSchemaCapabilities.cs` — Modify
**Why:** Implement the consolidated snapshot and migration facts.
**Done when:**
- `GetSnapshotInfo` parses once and returns the status fields, counts, and fingerprint.
- `GetSnapshotInfo` returns `snapshot_missing` when the snapshot file is absent.
- `ListMigrations(state, offset, limit)`:
  - `all` returns compiled migrations from `MigrationScanner`.
  - `applied` pages through `IDatabaseQueryCapabilities.ListMigrations("applied", ...)`.
  - `pending` computes `compiled.Except(applied)`; sets
    `PendingDetectionAvailable=false` when the DatabaseQuery page fails.
  - `offset`/`limit` are validated and clamped to the module limit.
- `SearchEfEntities` and `GetSnapshotTableSchema` are unchanged in this plan.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceServiceCapabilities.cs` — Modify
**Why:** Implement `get_server_info` and the extended refresh result.
**Done when:**
- `GetServerInfo` returns name/version/modules, the environment warnings, and the
  security policy in one call.
- `RefreshDiscoveryCatalog(scope)` invalidates matching entries, reports
  `Invalidated`, and returns the current fingerprint-store entries in `Sources`.
- `DockerPs` and `DockerLogs` are unchanged.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceApiCapabilities.cs` — Modify
**Why:** Implement one endpoint lookup with three lookup modes.
**Done when:**
- `SearchApiEndpoints` uses this precedence:
  1. `patterns` non-empty → `EndpointPatternMatcher.Resolve`.
  2. `operationId` non-empty → exact lookup.
  3. `method` + `route` → exact lookup, optionally filtered by `document`.
  4. otherwise → filtered/paged search.
- The result is always `IReadOnlyList<ApiOperationDto>`; detail lookups return zero
  or one item.
- Existing search filters and paging still work.
- `DiffOpenApiRuntimeRoutes` and `GetOpenApiSchema` keep their current shapes in this
  plan; Plan B fixes their correctness.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceTestingCapabilities.cs` — Modify
**Why:** Implement one execution entry point and one report entry point.
**Done when:**
- `ExecuteApi`:
  - `dryRun=true` returns `Mode="preview"` without a network call.
  - `GET` returns `Mode="readonly"`.
  - `DELETE` fails with the policy error before dispatch.
  - `POST`/`PUT`/`PATCH` require `Sql:TestDatabaseConfirmed=true`.
  - Unsupported verbs fail with a route/method validation error.
  - The result carries status, body, truncation, elapsed time, response headers, and
    `BaseUrlConfigured=true/false` rather than exposing the internal base URL.
- `GenerateReport`:
  - `Bug` renders the existing bug-register Markdown.
  - `SchemaInventory` renders the existing inventory Markdown.
  - `EndpointScenarios` renders Markdown (not a bare string list).
- `ValidateResponseStatus` is unchanged.

### Host surface

#### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceToolNames.cs` — Modify
**Done when:** The 18 old names are removed and these four are added:
`get_snapshot_info`, `get_server_info`, `execute_api`, `generate_report`.

#### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceTools.Schema.cs` — Modify
**Done when:**
- Add `[McpServerTool]` for `get_snapshot_info`.
- Change `list_migrations` to accept
  `string state = "applied"`, `int offset = 0`, `int limit = 100`.
- Remove the four snapshot tools and `list_pending_migrations`.
- Descriptions state the merged semantics and paging limits.

#### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceTools.Service.cs` — Modify
**Done when:**
- Add `[McpServerTool]` for `get_server_info`.
- Change `refresh_discovery_catalog` to accept `scope` and return the refresh result.
- Remove the three service-info tools, `invalidate_metadata_cache`, and
  `get_discovery_fingerprints`.

#### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceTools.Api.cs` — Modify
**Done when:**
- `search_api_endpoints` exposes `operationId`, `route`, `document`, and `patterns`
  parameters in addition to the current search filters.
- `get_api_endpoint_details` and `resolve_endpoint_pattern` are removed.
- The description explains the four lookup modes.

#### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceTools.Testing.cs` — Modify
**Done when:**
- Add `[McpServerTool]` for `execute_api` with `dryRun` and method dispatch.
- Add `[McpServerTool]` for `generate_report` with `kind` and kind-specific inputs.
- Remove the six merged testing tools.
- `validate_response_status` remains.

#### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceModuleRegistrationDescriptor.cs` — Modify
**Done when:** Exactly 17 capability entries remain; `execute_api` is the only
`CapabilityAccess.Write` entry in addition to any retained write surface; contracts
and source tags are unchanged.

### Tests and docs

#### `tests/AgentSession.MCP.AspNetIntelligence.Tests/ToolManifestTests.cs` — Modify
**Done when:**
- Count is 17 and contract count is 4.
- A test asserts the final 17 names exactly.
- A test asserts the 18 merged-away names are absent.
- Unique-operation-id test still passes.

#### `tests/AgentSession.MCP.AspNetIntelligence.Tests` — Add
**Done when:** Tests cover:
- `get_snapshot_info` status/summary/fingerprint in one payload.
- `get_server_info` combines capabilities, environment warnings, and policy.
- `refresh_discovery_catalog` returns invalidated count and sources.
- `search_api_endpoints` dispatch by patterns, operationId, method+route, and query.
- `execute_api` dispatch: dry-run, GET, DELETE rejection, POST gate, unsupported verb.
- `generate_report` dispatch for all three kinds.
- `list_migrations` state filtering and paging with a fake DatabaseQuery capability.

#### Tool descriptions and docs — Modify
**Done when:** Every surviving description names its absorbed capability and no
description references a removed tool name. Update the wiki pages under
`wiki/AspNetIntelligence/`:
- `tools/snapshot-tools.md` — move the four snapshot tools to one `get_snapshot_info`.
- `tools/service-tools.md` — move capabilities/policy and discovery/invalidate into
  `get_server_info` and `refresh_discovery_catalog`.
- `tools/diagnostics-tools.md` — move environment warnings into `get_server_info`.
- `tools/api-tools.md` — move details/pattern lookup into `search_api_endpoints`.
- `tools/test-tools.md` — move preview/read/mutation into `execute_api` and the three
  generators into `generate_report`.
- `tools/migration-tools.md` — move pending into `list_migrations`.
- `overview.md` and `README.md` — update the tool count and any workflow references.

## Ordered steps

### Phase 0 — Preflight
- [ ] 0.1 Confirm Plan C is complete and the host exposes 31 tools.
- [ ] 0.2 Confirm no uncommitted changes touch the files above.
- [ ] 0.3 Capture the current 31-tool manifest and the existing payloads for the
  tools being merged.

### Phase 1 — Contracts and DTOs
- [ ] 1.1 Add `SnapshotOverviewDto`, `ServerInfoDto`, `DiscoveryRefreshResultDto`,
  `MigrationPageDto`/`MigrationState`, `ApiExecutionResultDto`, and `ReportKind`.
- [ ] 1.2 Update the four capability interfaces.
- [ ] 1.3 Keep namespaces and serialization consistent with existing contracts.

### Phase 2 — Module implementations
- [ ] 2.1 Implement `GetSnapshotInfo` and the stateful `ListMigrations`.
- [ ] 2.2 Implement `GetServerInfo` and the extended refresh result.
- [ ] 2.3 Implement endpoint lookup dispatch.
- [ ] 2.4 Implement `ExecuteApi` dispatch and result mapping.
- [ ] 2.5 Implement `GenerateReport` dispatch and Markdown rendering.
- [ ] 2.6 Remove merged implementations and unused dependencies.

### Phase 3 — Host surface
- [ ] 3.1 Update tool-name constants.
- [ ] 3.2 Update the four host partials.
- [ ] 3.3 Update the registration descriptor to 17.
- [ ] 3.4 Rewrite descriptions for the merged tools.

### Phase 4 — Tests and docs
- [ ] 4.1 Update the manifest count and name assertions.
- [ ] 4.2 Add dispatch tests for every merged tool.
- [ ] 4.3 Add migration-state tests with a fake DatabaseQuery capability.
- [ ] 4.4 Update docs/descriptions and remove stale references.

### Phase 5 — Validation
- [ ] 5.1 Build the solution with 0 errors.
- [ ] 5.2 Run `AgentSession.MCP.AspNetIntelligence.Tests` and
  `AgentSession.MCP.ContractTests`.
- [ ] 5.3 Start the host and verify `tools/list` contains exactly 17 tools.
- [ ] 5.4 Exercise each new tool live:
  - `get_snapshot_info`
  - `get_server_info`
  - `refresh_discovery_catalog`
  - `search_api_endpoints` (query, operationId, method+route, patterns)
  - `execute_api` (dry-run, GET, DELETE policy, mutation gate)
  - `generate_report` (all three kinds)
  - `list_migrations` (`applied`, `pending`, `all`)
- [ ] 5.5 Record results in
  `KnowledgeBase/Plans/aspnet-intel-tool-merge.post-plan-evidence.md`.

## Validation

- `dotnet build AgentMcpHelper.slnx` → 0 errors.
- `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/...` → all pass.
- `dotnet test tests/AgentSession.MCP.ContractTests/...` → all pass.
- Live manifest reports exactly 17 tools.
- No architectural violation is introduced.

## Open decisions

- **Detail lookups return a list:** `search_api_endpoints` always returns
  `IReadOnlyList<ApiOperationDto>`; detail mode returns 0 or 1 item. This keeps one
  result shape for all four lookup modes.
- **`execute_api` result shape:** one `ApiExecutionResultDto` with nullable
  status/body fields rather than three separate DTOs. Preview mode leaves network
  fields null.
- **Base URL disclosure:** `execute_api` reports `BaseUrlConfigured` instead of the
  internal URL. Plan B removes any remaining preview disclosure.
- **`generate_report` output:** all kinds return Markdown, including endpoint
  scenarios, so the result shape is stable.
- **Refresh completeness:** this plan returns fingerprints already present in the
  store; Plan B makes refresh repopulate every source and fingerprint `openapi`,
  `runtime-routes`, `ef-snapshot`, and `migrations`.

## Risks and mitigations

- **Large surface change:** land in phases and keep the build green after each
  phase.
- **Signature churn:** update interfaces and host methods in the same commit as the
  capability implementations.
- **Dispatch ambiguity:** document and test precedence (patterns → operationId →
  method+route → search).
- **Write-policy regression:** `execute_api` must keep the DELETE guard and the
  test-database gate before any network call.

## Rollback

- Revert the single PR. The change is confined to the AspNetIntelligence contracts,
  capability implementations, host partials, descriptor, tests, and docs.
- If `execute_api` is problematic, revert that merge only; the other consolidated
  tools are independent.

## References

- `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md`
- `mcp-tool-tests/aspnet_intel-2026-11-05/requests-responses.md`
- `KnowledgeBase/Plans/aspnet-intel-tool-removal.md`
- `KnowledgeBase/Plans/aspnet-intel-defect-fixes.md`
