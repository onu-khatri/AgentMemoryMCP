# ASP.NET intelligence (api-db)

Installed executable: `{{EXE_PATH}}`

## Purpose

Reads a target ASP.NET Core repository and its live surfaces: OpenAPI/Swagger discovery,
endpoint search, EF Core models and snapshots, migrations and drift, API execution,
release/troubleshooting reports, and Docker diagnostics.

## Prerequisites

- Windows x64.
- .NET 11 ASP.NET Core Runtime (x64).
- `Repository__Id`.
- A local checkout of the target application for `TargetApp__SolutionRoot`.
- SQL Server access for database-related tools.
- Swagger/OpenAPI and execution base URLs for discovery and API testing.

## Required settings

| Variable | Meaning |
|---|---|
| `Repository__Id` | Stable lowercase repository identifier. Required. |
| `TargetApp__SolutionRoot` | Absolute local path to the target repository. |
| `TargetApp__AppConfigPath` / `ControllersPath` / `MigrationsPath` | Relative paths inside the target repository. |
| `TargetApp__SwaggerBaseUrl` / `ExecutionBaseUrl` / `SwaggerGroups` | Discovery and execution endpoints. |
| `Sql__ConnectionString` / `MSSQL_CONNECTION_STRING` | SQL connection string. |
| `Sql__ServerOverride` / `Sql__QueryTableBlocklist` / `Sql__DataQueryMaxRows` | SQL resolution and query bounds. |
| `Sql__TestDatabaseConfirmed` | Set `true` only after confirming the database is a test database. |
| `RequestAuth__*` | Default/mandatory headers and token retrieval. |
| `McpServer__ResponseOutputDirectory` | Optional directory for response payload files (`data`, `multipart`, `files`, `stream`); required only for file-output response kinds (e.g. `C:\Users\you\.onu\responses`). |
| `Docker__ComposeProjectPath` | Compose directory for Docker tools. |

## Launch

Normal use is through an MCP client. To launch manually for diagnostics:

```powershell
$env:Repository__Id = 'my-repo'
$env:TargetApp__SolutionRoot = 'C:\Git\MyApp'
$env:MSSQL_CONNECTION_STRING = '<connection-string>'
& "{{EXE_PATH}}"
```

## MCP client example (Claude Desktop shape)

For opencode, use the `mcp.servers` examples in `../MCP-CLIENT-CONFIG.md` (or the absolute path alternative).

Windows paths in JSON need doubled backslashes (`C:\\Users\\...`) or use forward slashes.

```json
{
  "mcpServers": {
    "onu-aspnet-intelligence": {
      "command": "{{EXE_PATH_JSON}}",
      "env": {
        "Repository__Id": "my-repo",
        "TargetApp__SolutionRoot": "C:\\Git\\MyApp",
        "Sql__TestDatabaseConfirmed": "false"
      }
    }
  }
}
```

## Tools

`get_server_info`, `refresh_discovery_catalog`, `list_openapi_documents`,
`search_api_endpoints`, `get_openapi_schema`, `diff_openapi_runtime_routes`,
`list_dbcontexts`, `search_ef_entities`, `get_snapshot_info`,
`get_snapshot_table_schema`, `list_migrations`, `compare_schema_sources`,
`execute_api`, `validate_response_status`, `generate_report`, `docker_ps`,
`docker_logs`.

## Security

Connection strings, tokens, and token-provider request bodies are secrets. Keep them in
the environment or a local `.env`, never in committed files. Leave
`Sql__TestDatabaseConfirmed` at `false` until the catalog is confirmed as a test database.
