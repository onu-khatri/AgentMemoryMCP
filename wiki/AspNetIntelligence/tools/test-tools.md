# TestTools

Class: `AgentSession.MCP.AspNetIntelligenceHost.AspNetIntelligenceTools` — API preview/execution, response validation, and report generation. Sources `api-testing`, `reporting`, `ef-migration-snapshot`.

| Tool | Policy | Purpose |
|------|--------|---------|
| `execute_api` | R/W | Preview (`dryRun`), GET, or POST/PUT/PATCH against the target |
| `validate_response_status` | R | Expected vs actual status |
| `generate_report` | R | Bug, schema-inventory, or endpoint-scenario Markdown |

## Tools

### `execute_api`
- **Purpose:** one entry point for preview and execution.
- **Modes:**
  - `dryRun=true` → preview only, no network call, no base-URL disclosure.
  - `GET` → read-only execution against the target app.
  - `POST`/`PUT`/`PATCH` → mutation against the confirmed test database.
  - `DELETE` → rejected before dispatch by policy.
- **Parameters:** `method`, `route`, `body`, `bearerToken`, `headers`, `cookies`, `dryRun`.
- **Returns:** `ApiExecutionResultDto` (mode, status, body, truncation, elapsed, response headers, `BaseUrlConfigured`).
- **Error codes:** `invalid_route` (non-relative route / unsupported verb), `forbidden_by_policy` (DELETE), `test_database_not_confirmed`, `source_unavailable` (no execution base URL), `not_authorized` (auth resolution).
- **Confidence:** validation/policy failures are `medium`; transport/source failures are `low`.
- **Replaces:** `build_api_request_preview`, `execute_api_readonly`, `execute_api_mutation`.

### `validate_response_status`
- **Purpose:** pass/fail for expected vs actual HTTP status.
- **Parameters:** `expectedStatus`, `actualStatus`.

### `generate_report`
- **Purpose:** generate Markdown for one of three report kinds.
- **Kinds:**
  - `bug` — consolidated bug register from `findings`.
  - `schema_inventory` — snapshot schema inventory.
  - `endpoint_scenarios` — scenario table from `method`, `route`, `requiredParameters`; includes concrete request values and expected statuses, and only adds a boundary row when a required parameter looks numeric/date.
- **Parameters:** `kind`, `findings`, `method`, `route`, `requiredParameters`.
- **Replaces:** `generate_bug_report`, `generate_schema_inventory_report`, `generate_endpoint_test_scenarios`.
