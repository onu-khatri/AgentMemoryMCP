# Setting `MSSQL_CONNECTION_STRING` (Windows)

The ASP.NET MCP (`aspnet_intel`) and the DAB SQL MCP (`sqlserver`) both read the single
`MSSQL_CONNECTION_STRING` environment variable at startup. It is wired to the DAB
process via `.opencode/opencode.json`, and the ASP.NET MCP reads it from its own process
environment. Neither server reads the application's config.

## Value

```text
Server=TLG-PF5R29H7;Initial Catalog=MIDA_loans_2026-09-17;Integrated Security=True;Persist Security Info=False;Encrypt=True;TrustServerCertificate=True
```

> Use a single server keyword. The original `local.config.json` had both
> `Data Source=localhost` and `Server=TLG-PF5R29H7` (conflicting aliases).
> DAB reads this value verbatim (it does not apply `Sql:ServerOverride`), so keep only
> `Server=...`.

## Commands (cmd.exe)

```bat
:: Persistent, current user — no admin (recommended)
setx MSSQL_CONNECTION_STRING "Server=TLG-PF5R29H7;Initial Catalog=MIDA_loans_2026-09-17;Integrated Security=True;Persist Security Info=False;Encrypt=True;TrustServerCertificate=True"

:: Persistent, all users — requires an elevated/admin prompt
setx /M MSSQL_CONNECTION_STRING "Server=TLG-PF5R29H7;Initial Catalog=MIDA_loans_2026-09-17;Integrated Security=True;Persist Security Info=False;Encrypt=True;TrustServerCertificate=True"

:: Temporary, current session only (not persisted)
set "MSSQL_CONNECTION_STRING=Server=TLG-PF5R29H7;Initial Catalog=MIDA_loans_2026-09-17;Integrated Security=True;Persist Security Info=False;Encrypt=True;TrustServerCertificate=True"
```

## Verify (in a NEW cmd window)

```bat
:: shows the value
echo %MSSQL_CONNECTION_STRING%

:: or query the registry directly
reg query HKCU\Environment /v MSSQL_CONNECTION_STRING
```

## Notes

- `setx` writes to the **User** environment and affects only **new** processes — reopen
  your terminal/IDE (and restart OpenCode) after setting it.
- For a machine-wide value use `setx /M` (elevated prompt only).
- The `set` variant is process-local and disappears when the window closes.