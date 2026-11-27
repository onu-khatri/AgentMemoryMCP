---
kind: implementation-plan
status: Approved
scope: defect-fix
change: aspnet-intel-tool-remediation
task: fix-aspnet-intel-defects
created_at: 2026-11-06
plan_version: 1
sequence: 3
approved_by: automated-plan-review-approval
approved_at: 2026-11-06
approval_notes: "Review passed: P0-P3 defects map to concrete files and tests, the snapshot fixture and live target verify the primary defect, the OpenAPI wrapper keeps the 17-tool count, and the recorder/refresh design is implementable without changing the merged surface."
---

# Plan B — Fix aspnet_intel correctness defects (17-tool surface)

## Goal

Fix the defects that make working tools return confident but wrong answers:

- **P0 snapshot projection:** remove the duplicate `Id` column, resolve FK principal
  table/columns, and make `primaryKey` stable on keyless tables.
- **P0 drift comparison:** normalize SQL Server type representations before comparing,
  so aliases such as `int`/`int(4)`, `bit`/`bit(1)`, and
  `rowversion`/`timestamp(8)` stop producing 100% false positives.
- **P1 route drift:** substitute or exclude `[controller]` templates and verify the
  `stale_documented_endpoint` direction.
- **P1 migrations:** stop counting `LibDbContextModelSnapshot` as a migration and
  therefore as pending.
- **P1 OpenAPI schemas:** make component-schema names discoverable without adding an
  18th tool.
- **P2 refresh:** make `refresh_discovery_catalog` actually repopulate and fingerprint
  every supported source, including `openapi`.
- **P3 response contract:** make failure confidence meaningful and use accurate error
  codes (`invalid_route`, `forbidden_by_policy`).
- **P3 test scenarios:** emit concrete values and expected status codes.

This plan runs after Plan C and Plan A, so it fixes only the final 17 tools.

## Source evidence

- `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md` — P0/P1/P2/P3 fix table,
  primary defect section, cross-cutting defects, and verification log.
- `mcp-tool-tests/aspnet_intel-2026-11-05/requests-responses.md` — tools 4–7, 12–19,
  21, 24–26, 28, 30–31, 36, and verification V1.

## Sequence

Plan C (remove) → Plan A (merge) → **Plan B (fix)**.

## Defect map

| Priority | Area | Defect |
|---|---|---|
| P0 | `SnapshotParser` | Duplicate `Id`; `<unresolved>` FK principals; missing `primaryKey` on keyless tables. |
| P0 | `SchemaComparer` | String comparison of store types; 100% false-positive drift. |
| P1 | `ControllerScanner`/`RouteCatalog` | `[controller]` templates reported as concrete routes. |
| P1 | `MigrationScanner` | Snapshot class emitted as a migration. |
| P1 | `GetOpenApiSchema` | No discoverable component names; inlined responses have no `$ref`. |
| P2 | `RefreshDiscoveryCatalog` | Invalidates but does not repopulate; `openapi` fingerprint missing. |
| P2 | `GetSnapshotTableSchema` | Inherits P0; shape varies when `primaryKey` is null. |
| P3 | `ExecuteApi` | `invalid_filter` for route shape; `not_authorized` for policy rejection; preview discloses base URL. |
| P3 | `GenerateReport` | Endpoint scenarios have no concrete values or expected statuses. |
| P3 | All tools | `confidence:"high"` on failures and degraded results. |

## Changes

### P0 — Snapshot projection

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Relational/SnapshotModel.cs` — Modify
**Why:** Surface unresolved-FK warnings instead of silently returning `<unresolved>`.
**Done when:** `SnapshotModel` carries
`IReadOnlyList<string> Warnings` in addition to `Tables` and `Fingerprint`; every
construction site supplies a list.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/SnapshotParser.cs` — Modify
**Why:** Correct the shared model that drives schema reads, drift, and reports.
**Done when:**
- **Deduplicate columns:** group by `StoreColumnName` (case-insensitive) and emit one
  column per store name. When duplicates exist, prefer the entry with a known
  `StoreType`/`HasColumnType` and merge `MappedPropertyNames` and non-null config values.
- **Resolve FK principals:** parse `HasOne<T>()`, `HasOne("Type")`, and
  `HasOne(typeof(Type))`; capture the principal CLR type, dependent columns,
  `HasPrincipalKey` columns, and `OnDelete` behavior. After all entity blocks are
  parsed, map the principal CLR type to its table and fill
  `PrincipalSchema`, `PrincipalTable`, and `PrincipalColumns` (falling back to the
  principal table's primary key).
- **Resolve split configuration:** collect `HasKey`, `ToTable`, and `HasOne` blocks
  that appear outside the main `Entity(...)` block and merge them by CLR type.
- **Stable primary key:** emit `new PrimaryKeyDto([])` for keyless tables instead of
  `null`, so `primaryKey` is always present.
- **Warnings:** add a warning for each FK that still cannot be resolved; do not emit
  `<unresolved>` silently.
- **Testability:** extract the syntax-parsing body into an internal/public
  `ParseText(string snapshotText)` used by `Parse()` and unit tests.
- **Fingerprint:** recompute from the corrected table set; document that the
  fingerprint changes once.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/SnapshotParser.cs` — `ParseForeignKey`
**Done when:** The method no longer hard-codes
`"dbo"`, `"<unresolved>"`, and `[]`. It records a pending FK keyed by the dependent
CLR type and principal CLR type.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceSchemaCapabilities.cs` — Modify
**Why:** Propagate snapshot warnings.
**Done when:** `GetSnapshotInfo`, `SearchEfEntities`, `GetSnapshotTableSchema`,
`CompareSchemaSources`, and the inventory report add `SnapshotModel.Warnings` to the
`ToolResult.Warnings` list.

### P0 — Type normalization

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/SqlTypeNormalizer.cs` — Add
**Why:** Convert SQL Server catalog and EF store-type strings to a canonical form.
**Done when:** The type exposes:
- `Canonicalize(string storeType)` returning a comparable representation.
- Rules:
  - Strip display widths for fixed-size types: `int(4)` → `int`, `bigint(8)` →
    `bigint`, `smallint(2)` → `smallint`, `tinyint(1)` → `tinyint`,
    `bit(1)` → `bit`.
  - Map `rowversion` and `timestamp(8)` to `rowversion`.
  - `datetime2` without a scale uses SQL Server's default scale 7.
  - Preserve `nvarchar`/`varchar`/`nchar`/`char` length; preserve `decimal`
    precision and scale, treating a missing scale as 0.
  - Normalize case and whitespace.
- `AreEquivalent(string left, string right, out bool representationalOnly)` reports
  whether the only difference is a display width or a synonym.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/SchemaComparer.cs` — Modify
**Why:** Stop flagging representation aliases as drift.
**Done when:**
- Type comparison uses `SqlTypeNormalizer`.
- A representational-only difference emits `type_mismatch` with
  `severity:"info"` and an explanation naming the alias; it is not a review-level
  finding.
- A real type/length/precision difference remains `severity:"review"`.
- Nullability, missing/extra table, missing column, and key checks still run.
- Expected real findings from the evidence remain visible:
  `datetime2(3)` vs `datetime2(7)`, `nvarchar(50)` vs `nvarchar(100)`, and
  `decimal(18,2)` vs `decimal(9)`.

### P1 — Route drift

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Catalog/ControllerScanner.cs` — Modify
**Why:** Emit concrete runtime routes, not templates.
**Done when:**
- `[controller]` is replaced by the controller class name without the `Controller`
  suffix.
- `[action]` is replaced by the action method name.
- `[area]` is replaced only when an `Area` attribute is present; otherwise the token
  is left and the route is marked non-concrete.
- Empty segments and double slashes are normalized.
- A route that still contains `[` or `]` is excluded from comparison and reported as
  a warning by the diff capability.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Catalog/RouteCatalog.cs` — Modify
**Why:** Make drift bidirectional and template-safe.
**Done when:**
- `Diff` continues to emit both `undocumented_endpoint` and
  `stale_documented_endpoint` (already present; add a focused regression test).
- Non-concrete routes are filtered before comparison.
- Findings carry a stable severity; use `review` for actionable drift and `info` for
  known representation-only cases.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceApiCapabilities.cs` — Modify
**Why:** Surface skipped templates and keep real drift.
**Done when:** `DiffOpenApiRuntimeRoutes` adds a warning for each skipped template
route and returns only concrete differences.

### P1 — Migration list

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/MigrationScanner.cs` — Modify
**Why:** A snapshot class is not a migration.
**Done when:**
- Files whose name ends with `ModelSnapshot` are skipped.
- If a `.Designer.cs` file exists, the migration id comes from its `[Migration]`
  attribute; otherwise the migration file must carry `[Migration]`. Files with no
  discoverable migration id are skipped; the fallback-to-file-name behavior is
  removed.
- `*.Designer.cs` files remain skipped.
- The returned list is ordered by migration id.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceSchemaCapabilities.cs` — Modify
**Why:** Pending migrations inherit the scanner bug.
**Done when:** `ListMigrations(pending)` computes `compiled.Except(applied)` from the
corrected scan and never includes `LibDbContextModelSnapshot`.

### P1 — OpenAPI schema discovery

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Api/ApiOperationDto.cs` — Modify
**Why:** The endpoint payload must expose a resolvable schema name when one exists.
**Done when:** The record carries the existing fields plus:
`string? RequestBodySchemaName` and `IReadOnlyList<string> ResponseSchemaNames` (or
equivalent names added to `RequestBodyDto`/`ResponseDto`).

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Api/RequestBodyDto.cs` — Modify
**Done when:** It carries `string? SchemaName` from `schema.Reference?.Id`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Api/ResponseDto.cs` — Modify
**Done when:** It carries `string? SchemaName` from `schema.Reference?.Id`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceApiCapabilities.cs` — Modify
**Why:** Make `get_openapi_schema` reachable without a new tool.
**Done when:**
- `GetOpenApiSchema` accepts an optional `name`.
- When `name` is empty, it returns the sorted component names from
  `document.Components.Schemas` and any `$ref` names found in the document's
  operations.
- When `name` is supplied, it resolves as today.
- When the document has no components and no references, the result is an explicit
  `not_found` with a warning that the document inlines its schemas.
- `LoadAsync` populates `SchemaName` on request/response DTOs from
  `schema.Reference?.Id`.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Api/SchemaInfoDto.cs` — Modify
**Why:** The caller needs both the discoverable names and the resolved schema.
**Done when:** Add `OpenApiSchemaResultDto(IReadOnlyList<string> Names,
SchemaInfoDto? Schema, bool InlineSchemasOnly)` and change
`GetOpenApiSchema(string document, string? name, CancellationToken)` to return
`ToolResult<OpenApiSchemaResultDto?>`. With `name` omitted, `Names` is populated and
`Schema` is null; with `name` supplied, `Schema` is populated.

### P2 — Discovery refresh

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Caching/DiscoveryFingerprintRecorder.cs` — Add
**Why:** One place records fingerprints for every source; refresh and read paths must
agree.
**Done when:** The recorder exposes:
- `RecordOpenApi(IReadOnlyList<ApiOperationDto>)`
- `RecordRuntimeRoutes(IReadOnlyList<RouteEntry>)`
- `RecordSnapshot(SnapshotModel?)`
- `RecordMigrations(IReadOnlyList<MigrationInfo>)`
Each method writes a stable fingerprint and count to `FingerprintStore` with a TTL.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceApiCapabilities.cs` — Modify
**Why:** Use the shared recorder and record `openapi` even when only document listing
runs.
**Done when:**
- `StoreDiscoveryFingerprints` delegates to `DiscoveryFingerprintRecorder`.
- `ListOpenApiDocuments` records the openapi fingerprint.
- `SearchApiEndpoints` records openapi and runtime-route fingerprints.
- `DiffOpenApiRuntimeRoutes` records both.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceServiceCapabilities.cs` — Modify
**Why:** Refresh must invalidate, repopulate, and report.
**Done when:**
- `RefreshDiscoveryCatalog(scope)` invalidates the matching store entries, then
  reloads and records the requested source(s):
  - `openapi` → OpenAPI documents and operations.
  - `runtime-routes` → controller scan.
  - `ef-snapshot` → snapshot parse.
  - `migrations` → migration scan.
  - `all` → all four.
- The result includes the invalidated count and the resulting `Sources`.
- `GetServerInfo` continues to combine capabilities, environment warnings, and
  security policy.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/DependencyInjection/AspNetIntelligenceServiceCollectionExtensions.cs` — Modify
**Done when:** `DiscoveryFingerprintRecorder` is registered as a singleton and
injected into the API and service capabilities.

### P3 — Error codes, confidence, and preview disclosure

#### `src/AgentSession.MCP.Core/Tooling/ErrorCodes.cs` — Modify
**Why:** Route shape is not a filter.
**Done when:** `InvalidRoute = "invalid_route"` exists; existing constants stay.

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceTestingCapabilities.cs` — Modify
**Why:** Accurate codes and no infrastructure disclosure in preview.
**Done when:**
- Relative-route violations use `ErrorCodes.InvalidRoute` in `ExecuteApi` (including
  the preview/dry-run path).
- Unsupported mutation verbs use `ErrorCodes.InvalidRoute`.
- DELETE uses `ErrorCodes.ForbiddenByPolicy` instead of `NotAuthorized`.
- The preview result reports `BaseUrlConfigured` and never returns the internal
  `ExecutionBaseUrl`.
- Auth-resolution failures use `invalid_route` only when they are route-shape
  failures; token/auth failures use `not_authorized`.
- `ReadonlyResponseDto` and `MutationResponseDto` are replaced by the Plan A
  `ApiExecutionResultDto`; response headers are populated from the HTTP response.

#### Failure confidence — Modify across AspNetIntelligence capabilities
**Why:** `high` on failures is meaningless.
**Done when:** A shared helper maps failure codes to confidence:
- `not_found`, `invalid_filter`, `invalid_route`, `forbidden_by_policy`,
  `test_database_not_confirmed` → `medium`.
- `source_unavailable`, `database_unavailable`, `snapshot_missing`,
  `query_timeout`, unknown → `low`.
Every `ToolResult.Fail` in AspNetIntelligence passes the mapped confidence.
Success confidence:
- Snapshot reads: `high`.
- `list_dbcontexts`: `medium` (source-derived).
- Drift: `medium`.
- OpenAPI with load warnings: `medium`; clean: `high`.
- `get_server_info`: `medium` when environment warnings exist, otherwise `high`.

### P3 — Test scenarios

#### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceTestingCapabilities.cs` — Modify
**Why:** Scenario descriptions are not actionable.
**Done when:** `GenerateReport(ReportKind.EndpointScenarios, ...)` returns Markdown
with one row per scenario:
- happy path with concrete query values or a JSON body example
- missing/blank required parameter
- unauthenticated request
- boundary values for declared numeric/date parameters only
Each row includes a concrete request and an expected status:
`2xx`/`201` for happy, `400` for missing/boundary, `401`/`403` for unauthenticated.
Do not emit a numeric/date boundary row when no numeric/date parameter exists.

### Docs

#### `wiki/AspNetIntelligence/tools/*.md` — Modify
**Why:** The documented behavior must match the fixed behavior.
**Done when:**
- `tools/ef-tools.md` and `tools/snapshot-tools.md` describe the resolved FK
  principals and the stable empty `primaryKey` for keyless tables.
- `tools/drift-tools.md` describes type normalization, `[controller]`
  substitution, and both drift directions.
- `tools/migration-tools.md` states that snapshot classes are excluded.
- `tools/api-tools.md` describes the optional-name schema listing and
  `invalid_route`/`forbidden_by_policy` codes.
- `tools/test-tools.md` describes concrete scenario values and expected statuses.
- `tools/service-tools.md` describes refresh repopulation/fingerprinting and failure
  confidence.

## Ordered steps

### Phase 0 — Preflight
- [ ] 0.1 Confirm Plan C and Plan A are complete and the host exposes 17 tools.
- [ ] 0.2 Re-read the findings verification log and freeze the expected live results.
- [ ] 0.3 Capture current payloads for `loan.B_Loan`, `list_migrations`,
  `compare_schema_sources`, `diff_openapi_runtime_routes`, and `get_openapi_schema`.

### Phase 1 — Snapshot projection
- [ ] 1.1 Add `SnapshotModel.Warnings`.
- [ ] 1.2 Extract `SnapshotParser.ParseText`.
- [ ] 1.3 Deduplicate columns.
- [ ] 1.4 Resolve FK principals and split configuration.
- [ ] 1.5 Emit an empty `PrimaryKeyDto` for keyless tables.
- [ ] 1.6 Propagate warnings from the schema capability.
- [ ] 1.7 Add `SnapshotParserTests` with inline snapshot fixtures.

### Phase 2 — Type normalization and drift
- [ ] 2.1 Add `SqlTypeNormalizer`.
- [ ] 2.2 Use it in `SchemaComparer`.
- [ ] 2.3 Mark representational differences `severity:"info"`.
- [ ] 2.4 Add `SchemaComparerTests` for aliases, real differences, and missing
  tables/columns.

### Phase 3 — Routes and migrations
- [ ] 3.1 Substitute `[controller]`/`[action]`/`[area]` in `ControllerScanner`.
- [ ] 3.2 Filter non-concrete routes and add warnings.
- [ ] 3.3 Add `stale_documented_endpoint` regression coverage.
- [ ] 3.4 Skip `ModelSnapshot` and non-`[Migration]` files.
- [ ] 3.5 Add `ControllerScannerTests` and `MigrationScannerTests`.

### Phase 4 — OpenAPI schema discovery
- [ ] 4.1 Add schema-name fields to request/response DTOs.
- [ ] 4.2 Add optional `name` behavior to `GetOpenApiSchema`.
- [ ] 4.3 Collect component names and `$ref` names.
- [ ] 4.4 Add tests with a fake document containing components and inline schemas.

### Phase 5 — Discovery refresh
- [ ] 5.1 Add `DiscoveryFingerprintRecorder`.
- [ ] 5.2 Record fingerprints from listing/search/diff paths.
- [ ] 5.3 Make refresh invalidate, repopulate, and report.
- [ ] 5.4 Add tests for `openapi`, `runtime-routes`, `ef-snapshot`, `migrations`,
  and `all`.

### Phase 6 — Error codes, confidence, and scenarios
- [ ] 6.1 Add `ErrorCodes.InvalidRoute`.
- [ ] 6.2 Use `invalid_route` and `forbidden_by_policy` in `ExecuteApi`.
- [ ] 6.3 Remove the internal base URL from preview results.
- [ ] 6.4 Add failure-confidence mapping and apply it.
- [ ] 6.5 Generate concrete endpoint scenarios with expected statuses.
- [ ] 6.6 Add tests for codes, confidence, and scenario content.
- [ ] 6.7 Update the AspNetIntelligence wiki pages to the fixed behavior.

### Phase 7 — Validation
- [ ] 7.1 Build with 0 errors.
- [ ] 7.2 Run AspNetIntelligence and Contract tests.
- [ ] 7.3 Live validation against `C:\Git\MIDALoans` and
  `MIDA_loans_2026-09-17`:
  - `get_snapshot_table_schema("loan","B_Loan")` → 24 columns, one `Id`, resolved
    FK principals, non-null `primaryKey`.
  - `get_snapshot_info` → column/FK totals no longer inflated.
  - `list_migrations` → no `LibDbContextModelSnapshot`; `state=pending` returns only
    `20261104165535_us-116152-1_1`.
  - `compare_schema_sources(snapshot, live, table=B_Loan)` → no alias-only
    `type_mismatch`; real length/precision differences remain.
  - `diff_openapi_runtime_routes` → no `[controller]` entries; check both drift
    directions.
  - `get_openapi_schema(document)` → returns discoverable names; resolve one name.
  - `refresh_discovery_catalog("openapi")` → result includes `openapi` in `Sources`;
    a second refresh shows the refreshed fingerprint and count.
  - `execute_api` dry-run, GET, DELETE, and mutation gate return the expected
    codes/confidence.
  - `generate_report` produces concrete scenarios with expected statuses.
- [ ] 7.4 Record results in
  `KnowledgeBase/Plans/aspnet-intel-defect-fixes.post-plan-evidence.md`.

## Validation

- `dotnet build AgentMcpHelper.slnx` → 0 errors.
- `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/...` → all pass.
- `dotnet test tests/AgentSession.MCP.ContractTests/...` → all pass.
- Live probes in Phase 7.3 match the expected results.
- No new architecture violations beyond the pre-existing unrelated failures.

## Open decisions

- **Snapshot `primaryKey` shape:** emit `primaryKey: { "columns": [] }` for keyless
  tables. This keeps one shape and fixes the consumer exception without changing the
  shared `RelationalTableDto`.
- **Type aliases:** keep `kind:"type_mismatch"` and use `severity:"info"` for
  representation-only differences. This avoids adding a new finding kind while
  preserving the recommendation from the findings.
- **OpenAPI schema discovery:** add an optional `name` to `get_openapi_schema` rather
  than adding `list_openapi_schemas`, so the final surface stays at 17 tools.
- **FK warnings:** unresolved principals remain `<unresolved>` only as a last resort,
  and each one adds a `ToolResult.Warnings` entry.
- **Confidence values:** `high` means the primary source was read successfully and no
  warnings apply; degraded/derived results are `medium`; transport/missing-source
  failures are `low`.

## Risks and mitigations

- **Snapshot parser behaviour change:** the fingerprint changes; add tests for the
  exact column/FK shape and validate against the real snapshot before merging.
- **FK resolution ambiguity:** support generic, string, and `typeof` principals;
  fall back to the principal table's PK; report unresolved cases as warnings.
- **Type normalization over-correction:** keep real length/precision/scale
  differences as `review`; only display-width/synonym differences become `info`.
- **Route substitution false confidence:** if a template cannot be resolved, exclude
  it and warn rather than emitting a fake concrete route.
- **Refresh cost:** refreshing `all` re-reads all sources; cap it by scope and keep the
  existing timeouts/resilience.

## Rollback

- Revert the single PR. The changes are confined to the AspNetIntelligence module,
  its contracts, host descriptions, and tests.
- If snapshot projection is risky, revert `SnapshotParser` plus its tests; the type
  normalization, route, migration, and OpenAPI fixes are independent.
- If refresh is risky, revert `DiscoveryFingerprintRecorder` and the refresh changes;
  the other fixes do not depend on them.

## References

- `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md`
- `mcp-tool-tests/aspnet_intel-2026-11-05/requests-responses.md`
- `KnowledgeBase/Plans/aspnet-intel-tool-removal.md`
- `KnowledgeBase/Plans/aspnet-intel-tool-merge.md`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/SnapshotParser.cs`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/SchemaComparer.cs`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Ef/MigrationScanner.cs`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Catalog/ControllerScanner.cs`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Catalog/RouteCatalog.cs`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceApiCapabilities.cs`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceServiceCapabilities.cs`
- `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceTestingCapabilities.cs`
