# Session coordination

Installed executable: `{{EXE_PATH}}`

## Purpose

Restart-safe agent session coordination: create or activate a session, list sessions,
append progress, claim tasks, resume a snapshot, and acknowledge a checkpoint. This
host has no external service dependency.

## Prerequisites

- Windows x64.
- .NET 10 ASP.NET Core Runtime (x64).
- `Repository__Id`.

## Required settings

| Variable | Meaning |
|---|---|
| `Repository__Id` | Stable lowercase repository identifier. Required. |
| `SystemStorage__Root` | Optional absolute storage root. Default `%USERPROFILE%\.codex\AgentMemory`. |

## Launch

Normal use is through an MCP client. To launch manually for diagnostics:

```powershell
$env:Repository__Id = 'my-repo'
& "{{EXE_PATH}}"
```

The host speaks JSON-RPC on stdio. It is not an HTTP server.

## MCP client example (Claude Desktop shape)

For opencode, use the `mcp.servers` examples in `../MCP-CLIENT-CONFIG.md` (or the absolute path alternative).

Windows paths in JSON need doubled backslashes (`C:\\Users\\...`) or use forward slashes.

```json
{
  "mcpServers": {
    "onu-session": {
      "command": "{{EXE_PATH_JSON}}",
      "env": {
        "Repository__Id": "my-repo"
      }
    }
  }
}
```

## Tools

`create_or_activate_session`, `list_agent_sessions`, `append_agent_memory`,
`coordinate_agent_task`, `resume_agent_session`, `checkpoint_agent_session`.

## Troubleshooting

- `Repository__Id` missing or invalid: the host fails validation on startup.
- Client shows no tools: confirm the client launches the `.exe` directly and that
  stdout is not wrapped by a logging script.
