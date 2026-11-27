# MCP client configuration examples

These examples are documentation only. The installer does not edit your client
configuration. Copy the entries you need and replace `my-repo` with your stable
repository ID.

## Do not use `%USERPROFILE%` in command paths

`%USERPROFILE%` is a `cmd.exe`/shell convention. MCP clients launch the executable
directly and do not expand it, so a command such as
`["%USERPROFILE%\\.onu\\session\\AgentSession.MCP.SessionHost.exe"]` will fail.

Use the client's own substitution syntax:

- opencode: `{env:USERPROFILE}` (documented environment substitution).
- Other clients: the absolute path shown by the installer, or the client's documented
  home/variable syntax if it has one.

The opencode example below is portable. The Claude Desktop and VS Code examples use the
absolute path installed on this machine.

## JSON escaping

Windows paths inside JSON/JSONC must escape every backslash. A single `\U` is an invalid
escape and the client fails with `InvalidEscapeCharacter`:

```json
"command": ["C:\\Users\\you\\.onu\\session\\AgentSession.MCP.SessionHost.exe"]
```

Forward slashes also work and avoid the issue:

```json
"command": ["C:/Users/you/.onu/session/AgentSession.MCP.SessionHost.exe"]
```

## opencode (local stdio, current config shape)

```json
{
  "mcp": {
    "servers": {
      "onu_session": {
        "type": "local",
        "command": ["{env:USERPROFILE}\\.onu\\session\\AgentSession.MCP.SessionHost.exe"],
        "environment": {
          "Repository__Id": "my-repo"
        }
      },
      "onu_memory": {
        "type": "local",
        "command": ["{env:USERPROFILE}\\.onu\\memory\\AgentSession.MCP.MemoryHost.exe"],
        "environment": {
          "Repository__Id": "my-repo"
        }
      },
      "onu_aspnet_intelligence": {
        "type": "local",
        "command": ["{env:USERPROFILE}\\.onu\\aspnet-intelligence\\AgentSession.MCP.AspNetIntelligenceHost.exe"],
        "environment": {
          "Repository__Id": "my-repo",
          "TargetApp__SolutionRoot": "C:\\Git\\MyApp",
          "Sql__TestDatabaseConfirmed": "false"
        }
      },
      "onu_source_code_analysis": {
        "type": "local",
        "command": ["{env:USERPROFILE}\\.onu\\source-code-analysis\\AgentSession.MCP.SourceCodeAnalysisHost.exe"],
        "environment": {
          "Repository__Id": "my-repo",
          "TargetApp__SolutionRoot": "C:\\Git\\MyApp"
        }
      },
      "onu_database_query": {
        "type": "local",
        "command": ["{env:USERPROFILE}\\.onu\\database-query\\AgentSession.MCP.DatabaseQueryHost.exe"],
        "environment": {
          "Repository__Id": "my-repo",
          "Sql__TestDatabaseConfirmed": "false"
        }
      }
    }
  }
}
```

Notes:

- Current opencode config nests servers under `mcp.servers`. Some older versions placed
  the server name directly under `mcp`; use the shape your version expects.
- Servers connect automatically. Remove a server or set `"disabled": true` to keep it
  configured without connecting.
- If `{env:USERPROFILE}` is empty in your environment, replace it with the absolute path
  printed by the installer.

## Absolute-path alternative

If your client does not support environment substitution, use the installed absolute
path. The installer prints this root and writes it into the per-host README files.

```json
{
  "mcp": {
    "servers": {
      "onu_session": {
        "type": "local",
        "command": ["{{TARGET_JSON}}\\session\\AgentSession.MCP.SessionHost.exe"],
        "environment": {
          "Repository__Id": "my-repo"
        }
      }
    }
  }
}
```

## Claude Desktop

```json
{
  "mcpServers": {
    "onu-session": {
      "command": "{{TARGET_JSON}}\\session\\AgentSession.MCP.SessionHost.exe",
      "env": {
        "Repository__Id": "my-repo"
      }
    }
  }
}
```

## VS Code (`.vscode/mcp.json`)

```json
{
  "servers": {
    "onu-session": {
      "type": "stdio",
      "command": "{{TARGET_JSON}}\\session\\AgentSession.MCP.SessionHost.exe",
      "env": {
        "Repository__Id": "my-repo"
      }
    }
  }
}
```

## Shared settings

| Variable | Meaning |
|---|---|
| `Repository__Id` | Stable lowercase repository identifier. Required. |
| `SystemStorage__Root` | Absolute storage root. Default `%USERPROFILE%\.codex\AgentMemory`. |
| `Host__ShutdownTimeoutSeconds` | Graceful shutdown bound (1-300). |
| `OnuObservability__*` | Telemetry. Remote export is off by default. |

Per-host settings are listed in each host's `README.md`.
