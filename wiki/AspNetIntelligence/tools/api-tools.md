# ApiTools

Class: `AgentSession.MCP.AspNetIntelligenceHost.AspNetIntelligenceTools` — Swagger/OpenAPI discovery, runtime route drift, and wildcard endpoint resolution. Read-only; sources `openapi`, `runtime-routes`, `drift`.

| Tool | Purpose |
|------|---------|
| `list_openapi_documents` | Swagger document/group names |
| `search_api_endpoints` | Search, exact lookup, and wildcard pattern resolution |
| `get_openapi_schema` | A resolved OpenAPI component schema |
| `diff_openapi_runtime_routes` | Swagger-vs-runtime differences (reason-coded) |

## Tools

### `list_openapi_documents`
- **Purpose:** the Swagger document/group names (e.g. `Loan`, `CreditLine`, `LobEntity`).
- **Parameters:** none.

### `search_api_endpoints`
- **Purpose:** one endpoint entry point with four lookup modes.
- **Precedence:**
  1. `patterns` — comma-separated wildcard patterns, `[METHOD] path`, `*` matches any segment(s).
  2. `operationId` — exact operation lookup.
  3. `method` + `route` (+ optional `document`) — exact route lookup.
  4. otherwise — search by `query`, `methods`, `tag`, `controller`, paged.
- **Returns:** a list; exact lookups return zero or one item.
- **Parameters:** `query`, `methods`, `tag`, `controller`, `operationId`, `method`, `route`, `document`, `patterns`, `pageSize`, `page`.
- **Replaces:** `get_api_endpoint_details`, `resolve_endpoint_pattern`.

### `get_openapi_schema`
- **Purpose:** discover component schema names or resolve one schema.
- **Parameters:** `document`, optional `name`.
- **Behavior:**
  - omit `name` → returns `Names` from component schemas and `$ref` targets; `InlineSchemasOnly=true` when none are discoverable
  - supply `name` → returns `Schema` (name, type, reference, properties)
- **Errors:** `not_found` when the document or schema name is absent; `source_unavailable` when Swagger cannot be read.

### `diff_openapi_runtime_routes`
- **Purpose:** reason-coded differences: `undocumented_endpoint` (runtime-only) vs `stale_documented_endpoint` (Swagger-only).
- **Parameters:** none.
