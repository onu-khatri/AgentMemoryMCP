# Source code analysis

Installed executable: `{{EXE_PATH}}`

## Purpose

Roslyn-based source and architecture analysis over a local .NET solution: symbol and text
search, solution overview, file content, call graph, runtime routes, endpoint execution
traces, DI registrations, EF Core model, database operations, change impact, compilation
diagnostics, exception flow, configuration usage, and warmup control.

## Prerequisites

- Windows x64.
- .NET 10 ASP.NET Core Runtime (x64).
- `Repository__Id`.
- The target solution checked out locally and referenced by `TargetApp__SolutionRoot`.
- The .NET SDK and reference assemblies needed by the analyzed solution.

The host warms up the Roslyn workspace before most tools return full data. During warmup,
tools return a `degraded` status with a retry hint. A `force_warm_up` tool and a
`--warmup-only` process mode are available.

## Required settings

| Variable | Meaning |
|---|---|
| `Repository__Id` | Stable lowercase repository identifier. Required. |
| `TargetApp__SolutionRoot` | Absolute local path to the target repository. |
| `SystemStorage__Root` | Optional absolute storage root for analysis snapshots. |
| `SourceCodeAnalysis__WarmupIntervalHours` / `WarmupRetryAfterSeconds` | Warmup scheduling and retry hints. |
| `SourceCodeAnalysis__MaxWarmupDurationMinutes` | Warmup wall-clock bound. |

## Launch

Normal use is through an MCP client. To launch manually for diagnostics:

```powershell
$env:Repository__Id = 'my-repo'
$env:TargetApp__SolutionRoot = 'C:\Git\MyApp'
& "{{EXE_PATH}}"
```

To warm up without starting the MCP server:

```powershell
$env:Repository__Id = 'my-repo'
$env:TargetApp__SolutionRoot = 'C:\Git\MyApp'
& "{{EXE_PATH}}" --warmup-only
```

## MCP client example (Claude Desktop shape)

For opencode, use the `mcp.servers` examples in `../MCP-CLIENT-CONFIG.md` (or the absolute path alternative).

Windows paths in JSON need doubled backslashes (`C:\\Users\\...`) or use forward slashes.

```json
{
  "mcpServers": {
    "onu-source-code-analysis": {
      "command": "{{EXE_PATH_JSON}}",
      "env": {
        "Repository__Id": "my-repo",
        "TargetApp__SolutionRoot": "C:\\Git\\MyApp"
      }
    }
  }
}
```

## Tools

`code_search`, `code_symbol`, `get_solution_overview`, `get_file_content`,
`search_code_text`, `get_method_call_graph`, `search_runtime_routes`,
`trace_endpoint_execution`, `get_service_registrations`,
`resolve_service_implementation`, `get_dbcontext_model`, `find_database_operations`,
`analyze_change_impact`, `get_compilation_diagnostics`, `trace_exception_flow`,
`find_configuration_usage`, `force_warm_up`.

## Troubleshooting

- Repeated `degraded` or `not-found` statuses: read the `warnings` field and confirm
  `TargetApp__SolutionRoot` points at the intended solution.
- Slow first call: expected during warmup. Call `get_solution_overview` with
  `includeReadiness: true` to inspect readiness.
- Missing reference assemblies: restore/build the target solution once on this machine.
