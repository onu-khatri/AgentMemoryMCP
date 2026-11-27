# DependencyTools

Source analysis now exposes one endpoint-wide trace and one route catalog. The old separate
`trace_endpoint_to_services`, `trace_endpoint_to_tables`, `search_controller_actions`, and
`get_controller_dependency_graph` tools were removed in the 16-tool remediation.

| Tool | Purpose |
|------|---------|
| `search_runtime_routes` | Concrete routes + controller grouping + authorization metadata |
| `trace_endpoint_execution` | Endpoint → handler → services → repositories → entities → DB operations |

## Tools

### `search_runtime_routes`
- **Purpose:** list routes discovered from controllers/minimal APIs, optionally grouped by
  controller, with `authorize`, `allowAnonymous`, policies, and roles.
- **Parameters:** `query`, `controllerFilter`, `httpMethod`, `includeAuthorization`, `groupByController`.

### `trace_endpoint_execution`
- **Purpose:** one bounded possible static flow for a route or controller/action. Include or hide
  services, tables, database operations, and authorization.
- **Parameters:** `httpMethod`, `route`, `controller`, `action`, `maxDepth`, `includeServices`,
  `includeTables`, `includeDatabase`, `includeAuthorization`.

> Results are static evidence, not runtime proof. Check `status`/`warnings`; unresolved branches
> are marked `inferred`/`unresolved`.
