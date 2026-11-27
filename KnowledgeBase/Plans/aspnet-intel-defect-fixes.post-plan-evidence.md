# Plan B — Post-plan evidence

Plan: `KnowledgeBase/Plans/aspnet-intel-defect-fixes.md`
Executed: 2026-11-06
Status: implemented

## Plan review

Decision: **Approved** (`status: Approved`,
`approved_by: automated-plan-review-approval`).

## Build and tests

```powershell
dotnet build AgentMcpHelper.slnx --nologo
```

Result: **0 errors**.

| Project | Result |
|---|---|
| `tests/AgentSession.MCP.AspNetIntelligence.Tests` | **Passed: 112, Failed: 0** |
| `tests/AgentSession.MCP.ContractTests` | **Passed: 9, Failed: 0** |
| `tests/AgentSession.MCP.UnitTests` | **Passed: 41, Failed: 0** |
| `tests/AgentSession.MCP.ArchitectureTests` | **Failed: 5, Passed: 27** — same pre-existing unrelated failures; no new edge from this change |

New coverage:
- duplicate identity column removed
- FK principal resolution
- keyless `primaryKey` shape
- owned-type column merge with `HasColumnName`
- nullable value/reference type handling
- type alias normalization (`int`/`int(4)`, `bit`/`bit(1)`, `rowversion`/`timestamp(8)`)
- real type/nullability/missing-column drift
- snapshot-class exclusion from migrations
- `[controller]` substitution
- OpenAPI schema name listing and resolution
- discovery refresh fingerprint recording
- error code and failure confidence
- live SQL catalog type formatting and nullability

## Live validation

Target: `C:\Git\MIDALoans`, database via `MSSQL_CONNECTION_STRING`.

| Probe | Result |
|---|---|
| `get_snapshot_table_schema(loan, B_Loan)` | **24 columns**, **1** `Id`, `primaryKey=["Id"]`, **6/6** FKs resolved, 0 warnings |
| `get_snapshot_info` | 698 tables, 10432 columns, 1279 FKs, **0 warnings**, `confidence=high` |
| `compare_schema_sources(snapshot, live, table=B_Loan)` | **0 differences** (was 25/25 `type_mismatch`) |
| `compare_schema_sources` on `assignment_document_workflow.SR_HelpPage_PrivilegeDocumentAssignmentWorkflow` | **0 differences**; owned `Video` column present, owner shadow key absent |
| `list_migrations(state=all)` | 204 real migrations, no `LibDbContextModelSnapshot` |
| `list_migrations(state=pending)` | 1 item: `20261104165535_us-116152-1_1` |
| `execute_api(GET, dryRun=true)` | `mode=preview`, `BaseUrlConfigured=true`, `confidence=high` |
| `execute_api(DELETE)` | `forbidden_by_policy`, `confidence=medium`, rejected before dispatch |
| `execute_api(GET, absolute route, dryRun=true)` | `invalid_route`, `confidence=medium` |
| `get_server_info` | 6 modules, `sqlReachable=true`, `confidence=high` |
| `refresh_discovery_catalog(ef-snapshot)` | source `ef-snapshot` recorded, `confidence=medium` |
| `generate_report(endpoint_scenarios)` | concrete `accessProfileId=1`, `Expected status` column, boundary row only for the numeric/date-looking parameter |

## Additional root causes found and fixed

The original findings attributed all drift to type comparison. Live evidence showed two
deeper sources in `SqlCatalogReader`:

1. **Catalog type formatting used raw `sys.columns` byte lengths.**
   - `int` became `int(4)`, `bit` became `bit(1)`, `timestamp` became `timestamp(8)`.
   - `nvarchar(50)` became `nvarchar(100)` because `max_length` is bytes.
   - `decimal(18,2)` became `decimal(9)` because `max_length` was used instead of
     precision/scale.
   Fixed by `FormatStoreType`, which emits canonical SQL types.
2. **Nullability was inverted.** `!is_nullable` was stored as `Nullable`; corrected to
   `is_nullable`.

The snapshot parser also needed two projection fixes beyond the plan:

3. **Owned types** (`OwnsOne`/`OwnsMany`) now merge their properties into the owning
   table using `HasColumnName`, and the owner shadow key is skipped.
4. **Missing-column comparison** previously dereferenced the absent right column after
   adding `missing_column`; now it continues immediately.

## Confidence

- **P0 snapshot projection: high** — 24 real columns on `B_Loan`, one `Id`, 6/6 FKs
  resolved, zero warnings, and a zero-difference live comparison.
- **P0 drift: high for tested tables** — `B_Loan` and the newly mapped owned-type table
  both compare to zero; alias-only findings are gone. Other tables are covered by
  unit cases but not exhaustively live-compared.
- **P1 migrations: high** — 204 real migrations and one pending item match the
  verification evidence.
- **P3 error codes/confidence/scenarios: high** — live codes and unit tests agree.
- **P1 OpenAPI live path: medium** — the target Swagger endpoint did not complete
  within the probe timeout; schema list/resolve and search dispatch are covered by
  deterministic fake-document tests.
- **P1 route diff live path: medium** — `[controller]` substitution is unit-tested and
  remaining templates are filtered; the live Swagger side could not be re-probed.

## Deviations

- Added `SqlCatalogReader` canonical type formatting and nullability correction; this
  is the actual source of the false drift and is required for the plan's P0 outcome.
- Added owned-type projection support discovered during live validation.
- Live OpenAPI and route-diff probes could not reach the target Swagger endpoint;
  compensated with unit tests and recorded the limitation above.
