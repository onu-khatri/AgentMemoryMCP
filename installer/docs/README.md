# ONU MCP hosts

Installed by `onu-mcp-hosts` {{VERSION}} into `{{TARGET}}`.

This folder contains the published Windows x64 binaries of the ONU AgentMcpHelper
stdio MCP hosts. Each host is installed into its own subfolder and is launched by
an MCP client, not normally by hand.

## Prerequisites

- Windows x64.
- .NET 10 ASP.NET Core Runtime (x64). Verify with:

  ```powershell
  dotnet --list-runtimes
  ```

  The output must include both `Microsoft.NETCore.App 10.x` and
  `Microsoft.AspNetCore.App 10.x`. Download:
  <https://dotnet.microsoft.com/download/dotnet/10.0>

- A stable `Repository__Id` for every host. Use lowercase letters, digits, and single
  hyphens (for example `my-repo`). Storage is keyed to this value.

## Installed layout

```text
{{TARGET}}
|-- README.md
|-- MCP-CLIENT-CONFIG.md
|-- install-manifest.json
`-- <host-id>
    |-- AgentSession.MCP.<Host>.exe
    |-- AgentSession.MCP.<Host>.dll
    |-- *.dll
    `-- README.md
```

Each installed host folder has its own `README.md` with required settings and an
example MCP client entry. `install-manifest.json` lists what was installed and when.

## Data storage

The installation folder is not the data folder. Hosts default their runtime storage to:

```text
%USERPROFILE%\.codex\AgentMemory
```

Override it per host with the absolute local setting `SystemStorage__Root`. Keep the
same root across restarts if you want sessions and memory to persist.

## Launch and configure

1. Open `MCP-CLIENT-CONFIG.md` in this folder.
2. Copy the snippet for your client and for each host you installed.
3. Set `Repository__Id` and the host-specific environment variables.
4. Point the client at the installed executable, for example:

   `{{TARGET}}\<host-id>\AgentSession.MCP.<Host>.exe`

The installer intentionally does not edit any client configuration.

Use the client's own path substitution in command paths. opencode supports
`{env:USERPROFILE}`; do not use `%USERPROFILE%` because clients that launch the
executable directly do not expand it.

## Multiple projects and clients

- Use a unique `Repository__Id` per project. Different IDs isolate sessions, learning,
  and Qdrant collections under the same storage root. Sharing an ID is intentional and
  means the instances share state.
- Multiple OpenCode instances for the same project and `Repository__Id` can run the same
  host executables concurrently. File-backed mutations are serialized by a cross-process
  repository lock, and task claims/operation IDs handle coordination.
- Source code analysis keeps its Roslyn workspace in memory per process and writes
  best-effort snapshots to `<TargetApp__SolutionRoot>\.tmp\sca`. Avoid running several
  analysis warmups for the same solution at once; concurrent warmups duplicate work.
- Run memory maintenance (reindex, model migration, compaction) from one instance at a
  time.
- Windows locks the running `.exe` and DLL files. Close all OpenCode/MCP client instances
  before reinstalling with `--force`; otherwise the installer reports that the host is
  running.

## Upgrade

Re-run the installer with `--force` to replace installed host folders:

```powershell
npx --yes onu-mcp-hosts --hosts session,memory --force
```

Or install from a shared tarball:

```powershell
npx --yes .\onu-mcp-hosts-<version>.tgz --hosts session,memory --force
```

Your data under `SystemStorage__Root` is not touched.

## Uninstall

1. Remove the host entry from your MCP client configuration.
2. Delete the host folder under `{{TARGET}}`.
3. Optionally edit or delete `install-manifest.json`.

## Security

- `MSSQL_CONNECTION_STRING`, `Sql__ConnectionString`, and
  `RequestAuth__TokenProvider__RequestBodyJson` are secrets. Keep them in the
  environment or a local `.env`, never in committed files.
- `TargetApp__SolutionRoot` is a local absolute path. The source-analysis hosts read
  that repository directly on this machine.
- Installer-owned help files may be replaced on upgrade. Do not store personal notes
  in the per-host `README.md`; use a separate file.
