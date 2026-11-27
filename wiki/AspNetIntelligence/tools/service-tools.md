# ServiceTools

Class: `AgentSession.MCP.AspNetIntelligenceHost.AspNetIntelligenceTools` — server identity, environment, security policy, and discovery refresh. Source `mcp-server`.

| Tool | Purpose |
|------|---------|
| `get_server_info` | Name, version, modules, environment warnings, and security policy in one call |
| `refresh_discovery_catalog` | Invalidate a scope and report affected entries + current fingerprints |

## Tools

### `get_server_info`
- **Purpose:** one consolidated diagnostic payload:
  - server name and version
  - advertised modules (`openapi`, `runtime-routes`, `ef-snapshot`, `migrations`, `drift`, `api-testing`)
  - environment warnings (`EnvironmentWarningsDto`)
  - security policy (`SecurityPolicyDto`)
- **Parameters:** none.
- **Replaces:** `get_mcp_capabilities`, `get_agent_environment_warnings`, `get_security_policy_summary`.

### `refresh_discovery_catalog`
- **Purpose:** invalidate cached discovery metadata for a scope, repopulate it, and report what changed.
- **Parameters:** `scope` — `openapi`, `runtime-routes`, `ef-snapshot`, `migrations`, or `all`.
- **Returns:** `DiscoveryRefreshResultDto` (`Scope`, `Invalidated`, `Sources`, `RefreshedAtUtc`).
- **Behavior:** `Sources` includes the refreshed fingerprints for the requested sources; `openapi`, `ef-snapshot`, `runtime-routes`, and `migrations` are recorded.
- **Replaces:** `get_discovery_fingerprints`, `invalidate_metadata_cache`.
