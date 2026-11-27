# onu-mcp-hosts

Interactive installer for the published ONU AgentMcpHelper stdio MCP hosts.

It installs only the hosts you select into one folder per host under
`%USERPROFILE%\.onu`, and copies help documentation into the same root.

Supported platform: **Windows x64**. The hosts are framework-dependent, so the target
machine needs the **.NET 10 ASP.NET Core Runtime (x64)** (`Microsoft.NETCore.App 10.x`
and `Microsoft.AspNetCore.App 10.x`).

## Install

From a shared tarball:

```powershell
npx --yes .\onu-mcp-hosts-<version>.tgz
```

From the npm registry:

```powershell
npx --yes onu-mcp-hosts
```

The installer shows a checkbox list. Up/Down moves, Space toggles, `a` selects all, and
Enter installs the selected hosts.

## Options

| Option | Behavior |
|---|---|
| `--all` | Install every host without prompting. |
| `--hosts <ids>` / `--host <id>` | Install the named hosts (comma-separated or repeated). |
| `--target <dir>` | Install root. Default `%USERPROFILE%\.onu`. Supports a leading `~`. |
| `--force` | Overwrite existing host folders. |
| `--skip-existing` | Keep existing host folders and skip them. |
| `--dry-run` | Show the plan without writing files. |
| `--list` | List available hosts. |
| `--skip-runtime-check` | Skip the .NET 10 runtime preflight. |
| `--no-color` | Plain output. |
| `--help`, `--version` | Usage or version. |

Host ids: `session`, `memory`, `aspnet-intelligence`, `source-code-analysis`,
`database-query`.

`--target` accepts `~` and `%VAR%` (for example `--target "%USERPROFILE%\.onu"`).
In MCP client command paths, however, use the client's own substitution syntax:
opencode supports `{env:USERPROFILE}`; `%USERPROFILE%` is not expanded when a client
launches the executable directly.

## Install layout

```text
%USERPROFILE%\.onu
|-- README.md
|-- MCP-CLIENT-CONFIG.md
|-- install-manifest.json
`-- <host-id>
    |-- AgentSession.MCP.<Host>.exe
    |-- *.dll
    `-- README.md
```

The installer does not edit client configuration. `MCP-CLIENT-CONFIG.md` contains
copy-paste examples only.

## Multiple clients and upgrades

- Use a unique `Repository__Id` per project; different IDs isolate storage and Qdrant
  collections, while the same ID intentionally shares them.
- Multiple OpenCode instances can run the same installed host executables concurrently.
  File-backed mutations are serialized by a cross-process repository lock.
- Run memory reindex/model migration/compaction from one instance at a time, and avoid
  concurrent source-analysis warmups for the same solution.
- Windows locks running `.exe`/DLL files. Close all clients before `--force` reinstall;
  the installer reports a clear error if a host is still running.

## Local development

Build the tarball from the repository root:

```powershell
pwsh ./installer/scripts/build-package.ps1 -Version 0.1.0
```

Build, install into the real `%USERPROFILE%\.onu`, and smoke-test the Session host:

```powershell
pwsh ./installer/scripts/test-local.ps1
```

Run the Node unit tests:

```powershell
node --test installer/test/args.test.js installer/test/hosts.test.js installer/test/install.test.js installer/test/prompt.test.js installer/test/target.test.js
```

The package has no runtime npm dependencies, so the generated `.tgz` installs offline.
