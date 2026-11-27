# Working evidence — npx host installer

## Decisions and rejected alternatives

| Decision | Chosen | Rejected | Reason |
|---|---|---|---|
| Platform | Windows x64 only | win/linux/mac multi-RID | User decision; matches `%USERPROFILE%\.onu` and keeps the tarball ~135 MB. |
| Publish mode | Framework-dependent, `PublishSingleFile=false` | Self-contained single-file | User asked for exe + DLLs; framework-dependent is ~135 MB total vs multiple hundreds of MB. |
| Runtime dependency | .NET 10 ASP.NET Core Runtime | Bundle runtime | User chose framework-dependent; preflight checks both `Microsoft.NETCore.App` and `Microsoft.AspNetCore.App`. |
| Prompt | Custom `node:readline` checkbox | `@inquirer/prompts` / `prompts` | Offline `.tgz` must not need registry resolution; no runtime deps. |
| Packaging | Staging folder + `npm pack <folder>` | Mutating tracked `package.json` version | Keeps the repo version static; `-Version` only affects the built tarball. |
| Registry | `hosts.json` read by Node and PowerShell | Duplicate host list in both | Prevents drift between build and installer. |
| Docs | Help docs only | Auto-write client config | User decision; avoids overwriting user configuration. |
| Local test | Real `%USERPROFILE%\.onu` | Temp-only install | User explicitly chose real local installation. |
| Smoke | Session host only | All hosts | Session has no external services; other hosts need target app, SQL, Ollama/Qdrant, so they are installed but not launched automatically. |

## Open design details to confirm during implementation

- Whether the npm package should be unscoped `onu-mcp-hosts` or scoped (for example
  `@onu/mcp-hosts`). The plan uses unscoped as the default.
- Whether short folder ids (`session`, `memory`, ...) are acceptable versus full
  `AgentSession.MCP.*Host` folder names. The plan uses short ids.
- Whether all hosts should start checked in the checkbox list. The plan starts them unchecked
  and requires an explicit selection (with `a` to select all).

## Risks and mitigations

- **Large tarball (~40-60 MB compressed).** Expected and accepted; build prints the size.
- **Missing .NET 10 ASP.NET Core Runtime.** Preflight fails with exit code 2 and a download hint.
- **Offline install.** No runtime deps; `npm exec --package <tgz>` works without registry.
- **Accidental overwrite.** Only `--force` deletes a destination, and only the known host folder.
- **Manifest corruption.** Unreadable manifest is replaced with a warning instead of failing.
- **CI drift.** A standalone installer workflow avoids the stale existing `ci.yml`.

## Revision history

- v1 (2026-11-11): initial plan drafted after user decisions on platform, packaging,
  distribution, local test target, and docs-only configuration.
- v1 implemented (2026-11-11): `installer/` package, harness scripts, docs, Node tests,
  and standalone workflow added. Verified 34 Node tests, a 52.4 MB tarball, temporary
  install, all five host `tools/list` smoke tests, and a real `%USERPROFILE%\.onu`
  quick install. Live tool counts corrected to session 6, memory 20,
  aspnet-intelligence 17, source-code-analysis 17, database-query 3.
- v1 follow-up (2026-11-11): clarified that MCP clients do not expand `%USERPROFILE%`.
  The opencode examples use `{env:USERPROFILE}` and the current `mcp.servers` shape;
  `--target` accepts `~`/`%VAR%` via `lib/target.js`.
- v1 follow-up (2026-11-11): documented multi-project/multi-instance behavior and added a
  locked-folder upgrade hint. Cross-process state safety comes from
  `RepositoryMutationLock` (FileShare.None under `.locks`), repository-scoped Qdrant
  collections, and per-process source-analysis state; Windows running-binary locks require
  closing clients before `--force` reinstall.
