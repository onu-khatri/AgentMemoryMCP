# DiagnosticsTools

Environment diagnostics are part of `get_server_info`.

| Tool | Purpose |
|------|---------|
| `get_server_info` | App/Swagger/SQL reachability, test-DB state, warnings, and security policy |

## `get_server_info`

- **Purpose:** report environment diagnostics and one warning per unmet precondition:
  - app execution base URL missing → API execution unavailable
  - Swagger base URL missing → discovery unavailable
  - SQL unreachable → live schema/data unavailable
  - test DB not confirmed → mutations/data queries disabled
- **Returns:** `ServerInfoDto` containing `EnvironmentWarningsDto` and `SecurityPolicyDto`.
- **Parameters:** none.
- **Replaces:** `get_agent_environment_warnings`.
