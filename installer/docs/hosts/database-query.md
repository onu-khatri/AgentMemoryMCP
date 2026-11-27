# Database query

Installed executable: `{{EXE_PATH}}`

## Purpose

Read-only (by default) live SQL Server access: database information, bounded table reads
with FK-to-lookup resolution, and applied/pending migration history.

## Prerequisites

- Windows x64.
- .NET 10 ASP.NET Core Runtime (x64).
- `Repository__Id`.
- SQL Server access through `MSSQL_CONNECTION_STRING` or `Sql__ConnectionString`.
- A confirmed test database before enabling data reads or non-SELECT commands.

## Required settings

| Variable | Meaning |
|---|---|
| `Repository__Id` | Stable lowercase repository identifier. Required. |
| `MSSQL_CONNECTION_STRING` | SQL connection string (Windows Integrated Security supported). |
| `Sql__ConnectionString` | Optional per-consumer connection string; falls back to `MSSQL_CONNECTION_STRING`. |
| `Sql__ServerOverride` | Optional server override applied to the resolved connection. |
| `Sql__QueryTableBlocklist` | Comma/semicolon-separated tables denied for data queries. |
| `Sql__DataQueryMaxRows` | Row cap for `query_table_records`. |
| `Sql__DataQueryTimeoutSeconds` | Command timeout. |
| `Sql__MigrationPageMaxRows` | Page size for `list_migrations` (default 100, max 1000). |
| `Sql__AllowedDestructiveCommands` | Destructive keywords the server may run (for example `INSERT,UPDATE`). Empty means read-only SELECT. |
| `Sql__TestDatabaseConfirmed` | Set `true` only after confirming the catalog is a test database. |

## Launch

Normal use is through an MCP client. To launch manually for diagnostics:

```powershell
$env:Repository__Id = 'my-repo'
$env:MSSQL_CONNECTION_STRING = '<connection-string>'
& "{{EXE_PATH}}"
```

## MCP client example (Claude Desktop shape)

For opencode, use the `mcp.servers` examples in `../MCP-CLIENT-CONFIG.md` (or the absolute path alternative).

Windows paths in JSON need doubled backslashes (`C:\\Users\\...`) or use forward slashes.

```json
{
  "mcpServers": {
    "onu-database-query": {
      "command": "{{EXE_PATH_JSON}}",
      "env": {
        "Repository__Id": "my-repo",
        "Sql__TestDatabaseConfirmed": "false"
      }
    }
  }
}
```

## Tools

`get_database_info`, `query_table_records`, `list_migrations`.

## Security

- Leave `Sql__AllowedDestructiveCommands` empty for read-only use.
- Leave `Sql__TestDatabaseConfirmed` at `false` until the resolved catalog is verified as a
  test database.
- Connection strings are secrets. Keep them in the environment or a local `.env`.
- Use `Sql__QueryTableBlocklist` to deny sensitive tables from data queries.
