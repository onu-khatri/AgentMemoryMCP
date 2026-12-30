# TestTools

Class: `AgentSession.MCP.AspNetIntelligenceHost.AspNetIntelligenceTools` — API preview/execution, response validation, and report generation. Sources `api-testing`, `reporting`, `ef-migration-snapshot`.

| Tool | Policy | Purpose |
|------|--------|---------|
| `execute_api` | R/W | Preview (`dryRun`), GET, or POST/PUT/PATCH against the target, including multipart/form and form-urlencoded requests |
| `validate_response_status` | R | Expected vs actual status |
| `generate_report` | R | Bug, schema-inventory, or endpoint-scenario Markdown |

## Tools

### `execute_api`
- **Purpose:** one entry point for preview and execution.
- **Modes:**
  - `dryRun=true` → preview only, no network call, no base-URL disclosure.
  - `GET` → read-only execution against the target app. `GET` never sends a body even when `body` or `parts` are supplied.
  - `POST`/`PUT`/`PATCH` → mutation against the confirmed test database; `multipart/form-data` and `application/x-www-form-urlencoded` requests also require `Sql:TestDatabaseConfirmed=true`.
  - `DELETE` → rejected before dispatch by policy.
  - Response kinds: `multipart/*` is parsed into parts; a `Content-Disposition` attachment with a file name is `files`; `text/event-stream` is `stream`; JSON and plain-text responses (including chunked JSON/text) stay inline via `Body` as `json`/`text`; other chunked responses without a length are `stream`; anything else is `data`. `data`/`multipart`/`files`/`stream` responses are written to files under `McpServer:ResponseOutputDirectory`.
- **Parameters:** `method`, `route`, `body`, `bodyContentType`, `parts`, `bearerToken`, `headers`, `cookies`, `dryRun`. `body` remains the JSON-string path (defaults to `application/json`); `bodyContentType` selects the request media type (`application/json` default with `body`, `application/x-www-form-urlencoded`, or `multipart/form-data`) and accepts a charset parameter; `parts` carry structured body parts (`name`, `value`, `fileName`, `fileContentType`, `contentBase64`), take precedence over `body` when supplied, honour `fileName`/`fileContentType` with or without `contentBase64`, and are limited to 100 parts with a 1,048,576-character content limit per part.
- **Returns:** `ApiExecutionResultDto` request fields (`Mode`, `Method`, `Route`, `StatusCode`, `Truncated`, `ElapsedMs`, `ResponseHeaders`, `HeaderNames`, request `ContentType`/`HasBody`, `BaseUrlConfigured`) plus the response envelope: `ResponseContentType`, `ResponseKind` (`json`/`text`/`data`/`multipart`/`files`/`stream`), `ResponseFiles` (`path`, `name`, `fileName`, `contentType`, `headers`, `sizeBytes`), `ResponseParts` (`name`, `fileName`, `contentType`, `headers`, `sizeBytes`, `content`, `filePath`, `contentBase64`), and `ResponseBodyBase64`. `Body` carries inline `json`/`text` content; `ResponseBodyBase64` and `ResponseParts[].contentBase64` are reserved (always null).
- **Error codes:** `invalid_route` (non-relative route / unsupported verb), `invalid_filter` (malformed part input: null part, blank part name, characters not allowed in a multipart header, invalid base64, invalid media type for `bodyContentType`/`fileContentType`, more than 100 parts, part content over 1,048,576 characters, `application/x-www-form-urlencoded` with no usable name/value field), `forbidden_by_policy` (DELETE), `test_database_not_confirmed`, `source_unavailable` (no execution base URL), `not_authorized` (auth resolution), `not_configured` (`McpServer:ResponseOutputDirectory` unset or unwritable for a file-output response kind; the message states the request was dispatched with its HTTP status).
- **Confidence:** validation/policy failures are `medium`; `not_configured` is `low`; transport/source failures are `low`.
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
