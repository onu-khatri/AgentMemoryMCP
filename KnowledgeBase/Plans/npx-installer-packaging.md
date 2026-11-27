---
kind: implementation-plan
status: Approved
scope: single-task
change: npx-host-installer
task: package-published-hosts-as-npx-installer
created_at: 2026-11-11
plan_version: 1
approved_by: user
approved_at: 2026-11-11
approval_notes: "Approved as proposed with package onu-mcp-hosts, short host folder ids, and all-checkboxes-unchecked default."
---

# Plan — Ship published hosts as a shareable npx installer

## Goal

- Add a self-contained npm package (`installer/`) that is packed into a shareable
  `.tgz` containing the published Windows x64 binaries (`.exe` + DLLs) of all five hosts:
  Session, Memory, ASP.NET intelligence, Source Code Analysis, and Database Query.
- Support both installation paths from the same package: local tarball
  (`npx ./onu-mcp-hosts-<version>.tgz`) and registry (`npx onu-mcp-hosts`).
- On launch, show a dependency-free checkbox list and install **only** the selected hosts
  into `%USERPROFILE%\.onu\<host-folder>\`, one folder per host.
- Copy installer-owned help documentation into `%USERPROFILE%\.onu\` so users can read
  prerequisites, launch commands, and MCP client configuration examples.
- Add a developer quick-install workflow that builds, packs, installs into the real
  `%USERPROFILE%\.onu`, and smoke-tests the installed Session host.
- Keep the package offline-shareable: no runtime npm dependencies and no registry lookup
  required when installing from a local `.tgz`.
- Do not modify any host runtime behavior, csproj publish settings, or module code.

## Changes

### `installer/hosts.json` — Add (single source of truth for both Node and PowerShell)

**Why (rule 4, 5, 6, 9):** Node and the PowerShell build script must agree on host IDs,
folders, projects, executables, docs, and prerequisites without duplicating the list.

**Contract impact:** New build-time manifest only; no runtime contract change.

**Done when:** The file contains exactly these entries, and each `project`, `executable`,
and `entryAssembly` exists in the repository/publish output (verified
`AgentMcpHelper.slnx:8-15`, `src/Hosts/AgentSession.MCP.SessionHost/AgentSession.MCP.SessionHost.csproj:4-8`):

```json
[
  {
    "id": "session",
    "displayName": "Session coordination",
    "folder": "session",
    "project": "src/Hosts/AgentSession.MCP.SessionHost/AgentSession.MCP.SessionHost.csproj",
    "executable": "AgentSession.MCP.SessionHost.exe",
    "entryAssembly": "AgentSession.MCP.SessionHost.dll",
    "tools": 6,
    "prerequisites": ["No external services"],
    "docs": "docs/hosts/session.md"
  },
  {
    "id": "memory",
    "displayName": "Agent memory",
    "folder": "memory",
    "project": "src/Hosts/AgentSession.MCP.MemoryHost/AgentSession.MCP.MemoryHost.csproj",
    "executable": "AgentSession.MCP.MemoryHost.exe",
    "entryAssembly": "AgentSession.MCP.MemoryHost.dll",
    "tools": 20,
    "prerequisites": ["Ollama + embeddinggemma (semantic recall)", "Qdrant (or lexical degraded mode)"],
    "docs": "docs/hosts/memory.md"
  },
  {
    "id": "aspnet-intelligence",
    "displayName": "ASP.NET intelligence (api-db)",
    "folder": "aspnet-intelligence",
    "project": "src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AgentSession.MCP.AspNetIntelligenceHost.csproj",
    "executable": "AgentSession.MCP.AspNetIntelligenceHost.exe",
    "entryAssembly": "AgentSession.MCP.AspNetIntelligenceHost.dll",
    "tools": 17,
    "prerequisites": ["TargetApp__SolutionRoot", "SQL Server connection", "Swagger/Execution URLs"],
    "docs": "docs/hosts/aspnet-intelligence.md"
  },
  {
    "id": "source-code-analysis",
    "displayName": "Source code analysis",
    "folder": "source-code-analysis",
    "project": "src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/AgentSession.MCP.SourceCodeAnalysisHost.csproj",
    "executable": "AgentSession.MCP.SourceCodeAnalysisHost.exe",
    "entryAssembly": "AgentSession.MCP.SourceCodeAnalysisHost.dll",
    "tools": 17,
    "prerequisites": ["TargetApp__SolutionRoot", ".NET SDK/reference assemblies for the analyzed solution"],
    "docs": "docs/hosts/source-code-analysis.md"
  },
  {
    "id": "database-query",
    "displayName": "Database query",
    "folder": "database-query",
    "project": "src/Hosts/AgentSession.MCP.DatabaseQueryHost/AgentSession.MCP.DatabaseQueryHost.csproj",
    "executable": "AgentSession.MCP.DatabaseQueryHost.exe",
    "entryAssembly": "AgentSession.MCP.DatabaseQueryHost.dll",
    "tools": 3,
    "prerequisites": ["MSSQL_CONNECTION_STRING (test database)"],
    "docs": "docs/hosts/database-query.md"
  }
]
```

### `installer/package.json` — Add

**Why (rule 5, 10):** npm needs package identity, the `bin` entry, and an explicit file list;
the package must declare no runtime dependencies so the `.tgz` works offline.

**Contract impact:** New distributable package. Version is the installer version and is copied
into `install-manifest.json`.

**Done when:** `name` is `onu-mcp-hosts`, `bin.onu-mcp-hosts` points to `bin/onu-mcp-hosts.js`,
`engines.node` is `>=18`, `files` includes `bin`, `lib`, `docs`, `hosts`, `hosts.json`, and
`README.md`, and there is no `dependencies` section (verified: repository has no root
`package.json`; only `.opencode/package.json` exists).

```json
{
  "name": "onu-mcp-hosts",
  "version": "0.1.0",
  "description": "Interactive installer for ONU AgentMcpHelper stdio MCP hosts.",
  "license": "UNLICENSED",
  "bin": { "onu-mcp-hosts": "bin/onu-mcp-hosts.js" },
  "engines": { "node": ">=18" },
  "files": ["bin", "lib", "docs", "hosts", "hosts.json", "README.md"],
  "scripts": {
    "test": "node --test test/args.test.js test/hosts.test.js test/install.test.js test/prompt.test.js test/target.test.js"
  }
}
```

### `installer/bin/onu-mcp-hosts.js` — Add

**Why (rule 5, 6, 7, 8):** This is the npx entrypoint that orchestrates args, preflight,
selection, installation, and output.

**Contract impact:** New CLI surface:

| Flag | Behavior |
|---|---|
| *(none)* | Interactive checkbox list (TTY only). |
| `--all` | Install every registry host without prompting. |
| `--hosts <ids>` / `--host <id>` | Install the named hosts (comma-separated or repeated). |
| `--target <dir>` | Install root; default `%USERPROFILE%\.onu`. Supports `~` and `%VAR%` expansion. |
| `--force` | Overwrite an existing host folder without asking. |
| `--skip-existing` | Keep an existing host folder and skip it. |
| `--dry-run` | Print the plan; write nothing. |
| `--list` | List registry hosts and exit. |
| `--skip-runtime-check` | Skip the .NET 10 runtime preflight. |
| `--no-color` | Plain output. |
| `--help`, `--version` | Usage/version and exit. |

**Done when:** The entrypoint has a `#!/usr/bin/env node` shebang, delegates to `lib/args.js`,
`lib/preflight.js`, `lib/prompt.js`, and `lib/install.js`, exits `0` on success, `1` on usage
error, `2` on preflight/platform failure, and `3` on install failure. In a non-TTY session
without `--all`/`--hosts`, it prints actionable usage instead of hanging.

### `installer/lib/args.js` — Add

**Why (rule 5, 6, 10):** Argument parsing must stay dependency-free and testable.

**Contract impact:** Pure `parseArgs(argv)` returning
`{ all, hostIds, target, force, skipExisting, dryRun, list, help, version, skipRuntimeCheck, color }`
and throwing a typed usage error for unknown flags or missing values.

**Done when:** It accepts `--flag value` and `--flag=value`, normalizes aliases
(`aspnet` → `aspnet-intelligence`, `sca` → `source-code-analysis`, `db` → `database-query`),
rejects unknown flags, and has no side effects (verified: no existing Node CLI in repo).

### `installer/lib/target.js` — Add

**Why (rule 5, 6):** `--target` must accept the same forms users naturally type,
including `~`, `%USERPROFILE%`, and other environment variables, while rejecting
unset variables with a clear error.

**Contract impact:** `resolveTarget(value, { home, env })` returns an absolute path;
`expandEnvironmentVariables(value, env)` is exported for tests.

**Done when:** A missing value defaults to `<home>/.onu`; `~` expands to the home
directory; `%USERPROFILE%` expands from the environment or falls back to the home
directory; other `%VAR%` values expand; an unset `%VAR%` throws `UsageError`.

### `installer/lib/hosts.js` — Add

**Why (rule 4, 6, 8):** Registry lookup and selection validation must be shared and testable.

**Contract impact:** Pure functions `loadHosts()`, `findHost(idOrAlias)`, `resolveSelection()`.

**Done when:** It requires `../hosts.json`, validates unique `id`/`folder`, exposes aliases, and
returns selected host objects in registry order. Selection returns a clear error naming the
invalid id and the valid ids.

### `installer/lib/prompt.js` — Add

**Why (rule 6, 10):** The checkbox list is the primary UX and must work in Windows terminals
without adding a registry dependency.

**Contract impact:** `selectHosts(hosts)` returns selected host ids; pure state helpers
(`toggle`, `toggleAll`, `move`) are exported for tests.

**Done when:** In a TTY it renders one row per host with `[x]`/`[ ]`, supports Up/Down, Space,
`a` (toggle all), Enter (confirm), and Ctrl+C (cancel); Enter with nothing selected re-prompts;
in a non-TTY it throws a usage error telling the user to pass `--all` or `--hosts`. The prompt
uses `node:readline` and `process.stdin.setRawMode(true)` only.

### `installer/lib/preflight.js` — Add

**Why (rule 4, 9):** Framework-dependent hosts require the .NET 10 runtime, including ASP.NET
Core (verified `...SessionHost.runtimeconfig.json` lists `Microsoft.NETCore.App` **and**
`Microsoft.AspNetCore.App` 10.0.0; `ServiceDefaults.csproj` has
`FrameworkReference Microsoft.AspNetCore.App`).

**Contract impact:** `checkPlatform()` and `checkDotNetRuntime()` returning
`{ ok, detail }`; no mutation.

**Done when:** It rejects non-`win32`/non-`x64` platforms with a clear message, runs
`dotnet --list-runtimes`, and requires both `Microsoft.NETCore.App 10.` and
`Microsoft.AspNetCore.App 10.`. On failure it prints the download hint for the .NET 10
ASP.NET Core Runtime and exits unless `--skip-runtime-check` is set. It handles
`dotnet` not being on `PATH` without throwing.

### `installer/lib/install.js` — Add

**Why (rule 6, 7, 8, 9, 12):** All filesystem effects must be centralized, safe, and testable.

**Contract impact:** `installHosts({ packageRoot, hosts, target, force, skipExisting, dryRun,
version, overwritePrompt })` returns `{ installed, skipped }`.

**Done when:**
- Source is `<packageRoot>/hosts/<host.id>`; destination is `<target>/<host.folder>`.
- `--force` removes only the known destination folder, never an arbitrary path.
- Existing destinations without `--force`/`--skip-existing` are confirmed interactively
  (`Overwrite? [y/N]`) or fail in non-interactive mode.
- Copies recursively with `fs.cpSync(src, dest, { recursive: true })`.
- Copies `docs/README.md` → `<target>/README.md` and
  `docs/MCP-CLIENT-CONFIG.md` → `<target>/MCP-CLIENT-CONFIG.md`, and each
  `docs/hosts/<id>.md` → `<target>/<host.folder>/README.md`; replaces `{{TARGET}}`,
  `{{VERSION}}`, `{{EXE}}`, and `{{HOST}}` placeholders.
- Writes/merges `<target>/install-manifest.json` (see `lib/manifest.js`).
- `--dry-run` performs no writes and reports the same planned actions.
- It verifies each source folder contains `executable`, `entryAssembly`, and
  `*.runtimeconfig.json` before copying and fails with a build-hint error otherwise.

### `installer/lib/manifest.js` — Add

**Why (rule 6, 8):** Partial installs must not erase previously installed hosts.

**Contract impact:** `readManifest(path)`, `mergeManifest(existing, entries, version)`,
`writeManifest(path, manifest)`.

**Done when:** A missing or unreadable manifest yields a fresh manifest with a warning instead
of throwing; an existing manifest is merged by host id; output is stable pretty JSON containing
`installer`, `version`, `target`, `installedAt`, and `hosts[id] = { folder, executable, version }`.

### `installer/docs/README.md` — Add

**Why (rule 5, 7):** Users need one authoritative readme in `%USERPROFILE%\.onu`.

**Contract impact:** Documentation only.

**Done when:** It covers: folder layout, .NET 10 ASP.NET Core Runtime x64 prerequisite,
`Repository__Id` requirement, default data root `%USERPROFILE%\.codex\AgentMemory` (verified
`README.md:21-23`, `SystemStorageOptions.cs:6-10`), how to launch each host, where the MCP
config examples live, upgrade via re-running `npx`, uninstall by deleting the host folder, and
the "help only, no config auto-write" boundary.

### `installer/docs/MCP-CLIENT-CONFIG.md` — Add

**Why (rule 5, 7):** Users must be able to wire installed binaries into their clients without
guessing.

**Contract impact:** Documentation only; it is explicitly example-only and is not written into
any client configuration.

**Done when:** It contains copy-paste examples for opencode (current `mcp.servers`
shape, `type: "local"`, `command` array using `{env:USERPROFILE}` instead of
`%USERPROFILE%`, no `enabled` field), Claude Desktop (`mcpServers`), and VS Code
(`servers`) using `C:\Users\<you>\.onu\<host-folder>\<Host>.exe` and `Repository__Id`,
plus an explicit warning that clients which launch the executable directly do not
expand `%USERPROFILE%`. Per-host environment tables match
`docs/consumer-connection-guide.md:45-111`.

### `installer/docs/hosts/session.md` — Add

**Why (rule 5, 7):** Per-host help for the dependency-free baseline host.

**Contract impact:** Documentation only.

**Done when:** It lists the 6 session tool names (verified `SessionToolNames.cs:9-14`), required
`Repository__Id`, storage default, launch command, and an example config. No external services.

### `installer/docs/hosts/memory.md` — Add

**Why (rule 5, 7):** Memory has semantic dependencies that must be documented before use.

**Contract impact:** Documentation only.

**Done when:** It lists the 20 `memory_*` tools, required `Repository__Id`, Ollama
`embeddinggemma`, Qdrant isolation, lexical degraded behavior during outages, and the relevant
`Memory__*`, `Embedding__*`, and `Qdrant__*` settings from
`docs/consumer-connection-guide.md:63-72`.

### `installer/docs/hosts/aspnet-intelligence.md` — Add

**Why (rule 5, 7):** This host cannot do useful work without target-app and SQL settings.

**Contract impact:** Documentation only.

**Done when:** It lists the 17 tools, required `TargetApp__SolutionRoot`, Swagger/Execution URLs,
`MSSQL_CONNECTION_STRING`/`Sql__ConnectionString`, `Sql__TestDatabaseConfirmed`, and the
security warning that tokens/connection strings are secrets (verified
`docs/consumer-connection-guide.md:74-93,141-145`).

### `installer/docs/hosts/source-code-analysis.md` — Add

**Why (rule 5, 7):** Users must know the host analyzes a local solution and warms up first.

**Contract impact:** Documentation only.

**Done when:** It lists the 17 tools, required `TargetApp__SolutionRoot`, .NET
SDK/reference-assembly expectation, cold-start/warmup behavior, and the `--warmup-only` launch
option (verified `Program.cs:23-65`). It notes graceful `degraded`/`not-found` statuses.

### `installer/docs/hosts/database-query.md` — Add

**Why (rule 5, 7):** Database access is the most security-sensitive installed host.

**Contract impact:** Documentation only.

**Done when:** It lists the 3 tools, required `MSSQL_CONNECTION_STRING`, Windows Integrated
Security, `Sql__TestDatabaseConfirmed`, read-only default (`Sql__AllowedDestructiveCommands`
empty), and `Sql__QueryTableBlocklist` (verified
`docs/consumer-connection-guide.md:95-111`).

### `installer/scripts/build-package.ps1` — Add

**Why (rule 4, 5, 13):** One reproducible command must publish all hosts, stage the package,
pack the `.tgz`, and produce integrity evidence.

**Contract impact:** New developer/CI build entrypoint.

**Done when:** With `[CmdletBinding()]` and `$ErrorActionPreference = 'Stop'`, parameters
`-Configuration Release`, `-Runtime win-x64`, `-Version`, `-OutputDir installer/dist`,
`-SkipPublish`, `-KeepPdb`, it:
1. Resolves the repo root and reads `installer/hosts.json` + `installer/package.json`.
2. For each host runs (verified working against `SessionHost`):

```powershell
dotnet publish <project> -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=false -p:DebugType=None -p:GenerateDocumentationFile=false `
  -o <staging>/hosts/<id> --nologo
```

3. Removes `*.pdb`/`*.xml` from staged hosts unless `-KeepPdb`.
4. Copies `package.json` (with the effective version), `bin`, `lib`, `docs`, `hosts.json`, and
   `README.md` into `<staging>`.
5. Asserts every staged host has `executable`, `entryAssembly`, `*.runtimeconfig.json`, and
   `*.deps.json`; fails listing the missing host otherwise.
6. Runs `npm pack <staging> --pack-destination <OutputDir>` and reports the `.tgz` path/size.
7. Writes `<tgz>.sha256` and prints the host-size table plus the runtime requirement reminder.

Expected sizes from the verification publish: Session 3.3 MB, Memory 5.7 MB,
ASP.NET intelligence 29.9 MB, Source Code Analysis 74 MB, Database Query 22.4 MB
(~135 MB uncompressed total).

### `installer/scripts/smoke-host.ps1` — Add

**Why (rule 8, 12):** The installed binary must be proven launchable, not just present.

**Contract impact:** Test-only script.

**Done when:** Parameters `-Executable`, `-RepositoryId installer-smoke`,
`-TimeoutSeconds 30`, and optional `-ExpectedTools`. It starts the exe with
`SystemStorage__Root` in a temp folder, `OTEL_SDK_DISABLED=true`,
`Observability__ExporterEnabled=false`, sends `initialize` + `notifications/initialized` +
`tools/list` over stdio, asserts every `-ExpectedTools` name is present, rejects non-JSON stdout,
kills the process, and exits non-zero with stderr on failure. This mirrors the proven shape of
`scripts/Test-PublishedMcp.ps1:5-120` but does not require Memory tools.

### `installer/scripts/test-local.ps1` — Add

**Why (rule 8, 9, 13):** The developer asked for a quick local install of the published version.

**Contract impact:** New developer workflow; writes to the real `%USERPROFILE%\.onu` by default.

**Done when:** Parameters `-Hosts`, `-Target` (default `$env:USERPROFILE\.onu`), `-TgzPath`,
`-SkipBuild`, `-SkipSmoke`, `-NoForce`:
1. Runs `build-package.ps1` unless `-SkipBuild`/`-TgzPath` is supplied.
2. Installs through the real consumer path:
   `npm exec --yes --package "<tgz>" -- onu-mcp-hosts --hosts <ids> --target <target> --force --no-color`
   (or `--all` when no hosts are given).
3. Runs `smoke-host.ps1` against
   `<target>\session\AgentSession.MCP.SessionHost.exe` with the six session tool names unless
   `-SkipSmoke`.
4. Prints the installed folders, manifest path, and help path for manual inspection.

### `installer/test/args.test.js` — Add

**Why (rule 12):** Argument behavior is the main failure-prone surface.

**Done when:** `node:test` covers `--all`, `--hosts a,b`, repeated `--host`, `--target`,
`--force`/`--skip-existing`, `--dry-run`, `--list`, unknown flags, missing values, and aliases.

### `installer/test/hosts.test.js` — Add

**Why (rule 4, 12):** Registry drift from the real host projects must fail fast.

**Done when:** `node:test` asserts exactly five unique hosts; every `project` path exists;
`executable`/`entryAssembly` are non-empty and match the project name; `folder` is unique and
path-safe; alias resolution works; invalid ids return the valid-id list.

### `installer/test/install.test.js` — Add

**Why (rule 6, 8, 12):** Filesystem decisions (overwrite/skip/manifest/docs) must be covered
without touching the real profile.

**Done when:** `node:test` uses `fs.mkdtempSync` fixtures to verify: fresh install copies files;
existing folder is skipped under `skipExisting`; `force` replaces; docs placeholders are
rendered; manifest merges a prior host instead of dropping it; `dryRun` writes nothing; a
source folder missing the executable fails with a build hint.

### `installer/test/prompt.test.js` — Add

**Why (rule 6, 12):** Checkbox state changes and stable line rendering are the main
error-prone prompt behaviors and can be tested without a TTY.

**Done when:** `node:test` covers initial unchecked state, wrapped cursor movement,
toggle select/deselect, select-all/clear-all, and stable rendering with selection marks.

### `installer/test/target.test.js` — Add

**Why (rule 5, 12):** Target expansion is user input and must not silently create a
literal `%USERPROFILE%` folder.

**Done when:** `node:test` covers the default `.onu` path, `~`, `%USERPROFILE%` with
and without an environment value, another `%VAR%`, and rejection of an unset variable.

### `installer/README.md` — Add

**Why (rule 5):** The npm package page and shared tarball need consumer instructions.

**Contract impact:** Documentation only.

**Done when:** It documents both install paths, all flags, the Windows x64 and .NET 10 ASP.NET
Core Runtime requirement, target layout, what is copied, and the local build/pack/test commands.

### `.gitignore` — Modify

**Why (rule 13):** Build output and the `.tgz` must not be committed.

**Contract impact:** Ignore rules only.

**Done when:** `installer/build/`, `installer/dist/`, and `installer/node_modules/` are ignored,
while `installer/hosts.json`, source, docs, and tests remain tracked. Existing
`publish/**/*.*` rule is untouched (verified `.gitignore:38`).

### `.github/workflows/installer.yml` — Add

**Why (rule 13):** The installer needs reproducible build + smoke evidence; the existing
`ci.yml` already references removed projects and is not a safe base (verified
`.github/workflows/ci.yml` references `AgentMemoryMCP.slnx` and `AgentSession.MCP.StdioHost`).

**Contract impact:** New standalone workflow; no change to existing workflows.

**Done when:** It triggers on `workflow_dispatch` (optional `version`) and tags matching
`installer-v*`, runs on `windows-latest` with .NET 10 and Node 22, executes
`node --test installer/test/args.test.js installer/test/hosts.test.js installer/test/install.test.js installer/test/prompt.test.js installer/test/target.test.js`, runs `installer/scripts/build-package.ps1`,
runs `installer/scripts/test-local.ps1 -TgzPath <built tgz> -Target <runner temp>/.onu`,
and uploads the `.tgz`, `.sha256`, and smoke output as artifacts.

### `README.md` — Modify

**Why (rule 5):** The repository readme is the entry point developers will read.

**Contract impact:** Documentation only.

**Done when:** A new "Install published hosts with npx" section after "Build and run" shows:

```powershell
pwsh ./installer/scripts/build-package.ps1
npx --yes ./installer/dist/onu-mcp-hosts-<version>.tgz
```

and a "Quick local install + smoke" line:

```powershell
pwsh ./installer/scripts/test-local.ps1
```

It states the Windows x64-only and .NET 10 ASP.NET Core Runtime prerequisites and links the
generated `%USERPROFILE%\.onu\README.md`.

## Ordered steps

1. **Add registry and package skeleton.** Create `installer/hosts.json`, `installer/package.json`,
   `installer/README.md`, and `.gitignore` entries. Completion: `node -e "require('./installer/hosts.json')"`
   succeeds and five hosts are listed.
2. **Implement pure libraries.** Add `lib/args.js`, `lib/hosts.js`, `lib/manifest.js`, and the
   prompt state helpers. Completion: `node --test installer/test/args.test.js installer/test/hosts.test.js`
   passes.
3. **Implement preflight and installer effects.** Add `lib/preflight.js`, `lib/install.js`, and
   `bin/onu-mcp-hosts.js`. Completion: `node --test installer/test/install.test.js` passes and
   `node installer/bin/onu-mcp-hosts.js --list` prints five hosts.
4. **Add help docs.** Write `docs/README.md`, `docs/MCP-CLIENT-CONFIG.md`, and the five
   `docs/hosts/*.md` files. Completion: placeholder rendering test passes and no unfilled
   `{{` tokens remain after a dry-run render.
5. **Add build and test scripts.** Implement `build-package.ps1`, `smoke-host.ps1`, and
   `test-local.ps1`. Completion: `pwsh ./installer/scripts/build-package.ps1` produces a tgz
   with all five host executables and `*.sha256`.
6. **Add CI workflow and root README section.** Completion: YAML parses; `README.md` links to
   the installer workflow and generated help path.
7. **Run the full local verification.** Completion: `pwsh ./installer/scripts/test-local.ps1`
   installs into `%USERPROFILE%\.onu`, the Session smoke returns the six tool names, and the
   manifest lists every selected host.

## Validation

- `node --test installer/test/args.test.js installer/test/hosts.test.js installer/test/install.test.js installer/test/prompt.test.js installer/test/target.test.js` — all unit tests pass.
- `node installer/bin/onu-mcp-hosts.js --list` — prints the five registry hosts.
- `node installer/bin/onu-mcp-hosts.js --hosts session --target <temp> --dry-run` — prints a
  plan and writes nothing.
- `pwsh ./installer/scripts/build-package.ps1 -Version 0.1.0` — creates
  `installer/dist/onu-mcp-hosts-0.1.0.tgz` and `.sha256`; every host folder contains its
  `.exe`, entry DLL, `*.runtimeconfig.json`, and `*.deps.json`.
- `tar -tzf installer/dist/onu-mcp-hosts-0.1.0.tgz` — contains `package/bin`, `package/lib`,
  `package/docs`, `package/hosts.json`, and `package/hosts/<id>/<Host>.exe` for all five hosts.
- `pwsh ./installer/scripts/test-local.ps1 -TgzPath <tgz>` — installs into
  `%USERPROFILE%\.onu`, smoke-tests the Session host, and prints the manifest path.
- Re-run with `-Hosts memory` — only `memory` is added/updated; the existing `session` manifest
  entry remains.
- Negative: run on a non-x64/off-Windows platform or with .NET 10 ASP.NET Core absent — exits
  `2` with the exact prerequisite message (use `--skip-runtime-check` to observe the next step).
- Package hygiene: the staged package contains no `.pdb`, `.xml`, NuGet `obj`, host build folders, or test files (the CLI's own `package/bin` folder is expected)
  unless `-KeepPdb` is set.

## Open decisions

- **Package identity:** `onu-mcp-hosts` (unscoped) and bin `onu-mcp-hosts`. If the npm scope
  should be used, confirm the scope (for example `@onu/mcp-hosts`) before publishing.
- **Folder names:** short IDs (`session`, `memory`, `aspnet-intelligence`,
  `source-code-analysis`, `database-query`) rather than full project names. Confirm if full
  `AgentSession.MCP.*Host` folder names are preferred.
- **Default checkbox state:** all hosts start unchecked; `a` selects all; Enter with none
  re-prompts. Confirm if all should start checked instead.
- **Smoke scope:** the local test smoke-tests Session only because it has no external
  dependencies; other hosts are installed but not executed unless a `-SmokeAll` follow-up is
  requested.

## References

- `npx-installer-packaging.pre-plan-evidence.md` — rule inventory, reconnaissance log, publish
  measurements, and current-state notes; read before implementation if a design choice is
  questioned.
- `npx-installer-packaging.working-evidence.md` — rejected alternatives and decision rationale
  (zero-dependency prompt, staging folder, framework-dependent publish); read when revising the
  plan.
- `npx-installer-packaging.post-plan-evidence.md` — created empty for implementation results;
  fill with build/test/smoke command output during execution.
