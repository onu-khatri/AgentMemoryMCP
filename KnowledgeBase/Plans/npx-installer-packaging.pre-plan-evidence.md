# Pre-plan evidence — npx host installer

## Rule inventory

1. Do not modify production code before a reviewable plan is approved (user instruction;
   `AGENTS.md` workflow convention).
2. Each module ships its own stdio host under `src/Hosts/`; a client launches only the hosts
   whose tools it needs (`README.md:19`).
3. `Repository__Id` is required and storage defaults to
   `%USERPROFILE%/.codex/AgentMemory` (`README.md:21-23`, `SystemStorageOptions.cs:6-10`).
4. Publish must produce `.exe` + DLLs for Windows x64, not a single file. Verified: default
   csproj sets `PublishSingleFile=true`, so the build must override it to `false`.
5. The installer writes help documentation only; it must not auto-write client configuration
   (user decision, 2026-11-11).
6. Install target is `%USERPROFILE%\.onu` with a separate folder per host (user decision).
7. Both local `.tgz` sharing and npm-registry distribution must work (user decision).
8. The developer quick-install path installs into the real `%USERPROFILE%\.onu` and smoke-tests
   the published binary (user decision).
9. Windows x64 only for this iteration (user decision).
10. The shared `.tgz` must work offline: no runtime npm dependencies and no npm registry lookup.
11. Follow existing script conventions: `[CmdletBinding()]`, `$ErrorActionPreference = 'Stop'`,
    explicit parameter validation (`scripts/Test-PublishedMcp.ps1:1-11`).
12. Prefer built-in test tooling for new Node code (`node:test`) to avoid dependency risk.
13. Do not commit build artifacts; `publish/**/*.*`, `.tmp/`, `.worktrees/` are already ignored
    (`.gitignore:38-40`).
14. Existing `.github/workflows/ci.yml` is stale (references removed `AgentMemoryMCP.slnx` and
    `AgentSession.MCP.StdioHost`); add a standalone installer workflow instead of editing it.

## Reconnaissance log

| Seed | Question | Evidence opened |
|---|---|---|
| Host list | Which hosts must be packaged? | `AgentMcpHelper.slnx:8-15` — Hosting + 5 hosts |
| Host project shape | What publish settings exist? | `src/Hosts/AgentSession.MCP.SessionHost/AgentSession.MCP.SessionHost.csproj:1-8` — `OutputType Exe`, `PublishSingleFile true`; same in Memory/AspNet; SCA/DBQ add `PublishReadyToRun true` |
| Entrypoints | What do the hosts expose and require? | `SessionHost/Program.cs:8-20`, `MemoryHost/Program.cs:8-24`, `AspNetIntelligenceHost/Program.cs:8-21`, `SourceCodeAnalysisHost/Program.cs:23-65`, `DatabaseQueryHost/Program.cs:8-20` |
| Shared bootstrap | How are env settings bound? | `StdioHostLauncher.cs:25-90`, `HostingOptions.cs:9-24`, `SystemStorageOptions.cs:6-10`, `RepositoryOptions.cs:3-9` |
| (rule 1) Target-app settings | What does the ASP.NET host need? | `docs/consumer-connection-guide.md:45-111` |
| (rule 1) Runtime dependencies | Does framework-dependent publish need ASP.NET Core? | `src/AgentSession.MCP.ServiceDefaults/AgentSession.MCP.ServiceDefaults.csproj` — `FrameworkReference Microsoft.AspNetCore.App`; published `runtimeconfig.json` lists `Microsoft.NETCore.App` + `Microsoft.AspNetCore.App` 10.0.0 |
| (rule 2) Tool names | Which names should the smoke assert? | `src/Hosts/AgentSession.MCP.SessionHost/SessionToolNames.cs:9-14` |
| (rule 11) Existing smoke shape | Can `Test-PublishedMcp.ps1` be reused? | `scripts/Test-PublishedMcp.ps1:1-120` — asserts combined Session+Memory tools, so it is not suitable for a single Session host |
| (rule 14) CI state | Is existing CI usable as a base? | `.github/workflows/ci.yml` — stale solution/project names |
| (rule 13) Ignore rules | Where should build output go? | `.gitignore:38-40` — `publish/**/*.*`, `.tmp/`, `.worktrees/` |
| Plan convention | Where do plans live and what shape? | `KnowledgeBase/Plans/database-query-defect-fixes.md:1-40` |

## Publish verification (executed 2026-11-11)

Command per host:

```powershell
dotnet publish src/Hosts/<Host>/<Host>.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=false -p:DebugType=None -o <temp>/<Host>
```

| Host | Size | Top-level DLLs |
|---|---:|---:|
| Session | 3.3 MB | 20 |
| Memory | 5.7 MB | 25 |
| ASP.NET intelligence | 29.9 MB | 59 |
| Source Code Analysis | 74 MB | 69 |
| Database Query | 22.4 MB | 40 |
| **Total** | **135.4 MB** | — |

Warnings observed: NU1902/NU1903 for `System.Security.Cryptography.Pkcs 9.0.4` (pre-existing
package vulnerability, unrelated to packaging). Publish otherwise succeeded for all hosts.

## Current-state notes

- No installer, npm package, or `package.json` exists at the repository root; only
  `.opencode/package.json` exists for opencode tooling.
- `publish/` at the root contains unrelated test/coverage output and is gitignored; it is not
  a release staging folder.
- Local runtimes present: `Microsoft.NETCore.App 10.0.13` and
  `Microsoft.AspNetCore.App 10.0.13`, so the preflight check is testable on this machine.
- `npx`/`npm exec` with a local `.tgz` requires the package's bin to resolve without runtime
  dependencies; the zero-dependency design avoids registry access.

## Anti-anchoring notes

- Do not copy the stale `ci.yml` publish command (`src/AgentSession.MCP.StdioHost` is gone).
- Do not reuse `scripts/Test-PublishedMcp.ps1` for the smoke test; it requires Memory tools that
  a Session-only install does not expose.
- Do not reuse the root `publish/` folder; use a dedicated `installer/build/` staging folder.
- Do not assume `PublishSingleFile=true` is acceptable; the user explicitly asked for executable
  plus DLL files.
