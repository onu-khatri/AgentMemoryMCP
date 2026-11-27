# Post-plan evidence — npx host installer

Status: Implemented and locally verified (2026-11-11).

## Node unit tests

Command:

```powershell
node --test installer/test/args.test.js installer/test/hosts.test.js installer/test/install.test.js
```

Result: **35 passed, 0 failed**.

## CLI checks

```powershell
node installer/bin/onu-mcp-hosts.js --list
node installer/bin/onu-mcp-hosts.js --version
```

Result: lists `session`, `memory`, `aspnet-intelligence`, `source-code-analysis`,
`database-query`; version `0.1.0`.

Non-TTY without selection exits `1`:

```text
Error: No interactive terminal detected. Re-run with --all or --hosts <ids>.
```

Unknown host id exits `1` (no stack trace):

```text
Error: Unknown host "nope". Valid hosts: session, memory, aspnet-intelligence, source-code-analysis, database-query.
```

## Package build

Command:

```powershell
./installer/scripts/build-package.ps1 -Version 0.1.0
```

Result:

```text
Package: D:\RND\ONU\AgentMemoryMCP\installer\dist\onu-mcp-hosts-0.1.0.tgz
Size:    52.4 MB
SHA256:  5c812c751a1a5b54005b752a116bccd25472b9212b866ceb1bb2e4fcf6bac493
session                      3.3 MB
memory                       5.7 MB
aspnet-intelligence         29.9 MB
source-code-analysis          74 MB
database-query              22.4 MB
```

Tarball contains `package/bin`, `package/docs`, `package/lib`, `package/hosts.json`,
`package/README.md`, and all five host folders. Each host folder contains its `.exe`,
entry DLL, `*.runtimeconfig.json`, `*.deps.json`, and dependency DLLs. No `.pdb` or
`.xml` files are staged (the CLI's own `package/bin` folder is expected).

## Consumer-path install (temporary target)

Command:

```powershell
npm exec --yes --package <tgz> -- onu-mcp-hosts --hosts session --target <temp> --force --no-color
```

Result: exit `0`; session host, root `README.md`, `MCP-CLIENT-CONFIG.md`, and
`install-manifest.json` written. No unreplaced `{{...}}` placeholders remain.

## Smoke tests on installed hosts

Session (from real `%USERPROFILE%\.onu`):

```text
PASS: ...\session\AgentSession.MCP.SessionHost.exe launched and listed 6 tools.
PASS: expected tools present: create_or_activate_session, list_agent_sessions,
append_agent_memory, coordinate_agent_task, resume_agent_session, checkpoint_agent_session.
```

All installed hosts (tools/list):

| Host | Result |
|---|---|
| session | PASS, 6 tools |
| memory | PASS, 20 tools |
| aspnet-intelligence | PASS, 17 tools |
| source-code-analysis | PASS, 17 tools |
| database-query | PASS, 3 tools |

Tool counts were corrected from live `*ToolNames.cs` files after the initial plan draft:
ASP.NET intelligence is 17 (not 45), source code analysis is 17, database query is 3.

## Real local quick install

Command:

```powershell
./installer/scripts/test-local.ps1 -TgzPath installer\dist\onu-mcp-hosts-0.1.0.tgz
```

Result: installs all five hosts to `C:\Users\anup.singh1\.onu`, writes the manifest, and
passes the Session smoke test. Re-running with the rebuilt tarball also verified `--force`
overwrite behavior.

## Config-path guidance correction

- `%USERPROFILE%` is not expanded by clients that launch the executable directly.
  The generated `MCP-CLIENT-CONFIG.md` now warns about this and uses opencode's
  documented `{env:USERPROFILE}` substitution in the command path.
- The opencode example now uses the current `mcp.servers` shape and no longer sets the
  obsolete `enabled` field.
- `--target` now accepts `~`, `%USERPROFILE%`, and other `%VAR%` values; an unset
  `%VAR%` fails with a usage error instead of creating a literal folder.
- Verification: 34 Node tests pass, including target expansion and prompt state tests.

## Multi-instance behavior

- Same installed `.exe` can be launched by multiple OpenCode/project instances.
- Use a unique `Repository__Id` per project; different IDs isolate sessions, learning, and
  Qdrant collections. Same ID intentionally shares state.
- File-backed mutations are serialized cross-process by `RepositoryMutationLock` using a
  `FileShare.None` lock at `<SystemStorage__Root>\.locks\<repository-id>.lock`.
- Qdrant collections are repository-scoped (`<prefix>_<repository-id>` + fingerprint hash).
- Source-analysis locks are in-process only; `.tmp/sca` snapshots are atomic but concurrent
  warmups duplicate work, so run one warmup per solution at a time.
- Windows locks running host executables/DLLs. `--force` reinstall now reports a clear
  "Close all MCP client/OpenCode instances" error when a host folder is locked.
- Verification: 35 Node tests pass, including the locked-folder upgrade hint.

## Config-path guidance correction

- Windows paths in JSON/JSONC must double every backslash (or use forward slashes); the
  generated help now includes this note after the InvalidEscapeCharacter report.

## Notes

- Publish warnings NU1902/NU1903 for `System.Security.Cryptography.Pkcs 9.0.4` are
  pre-existing package-vulnerability warnings, unrelated to packaging.
- `NODE_TLS_REJECT_UNAUTHORIZED` warning during `npm exec` comes from the local npm
  environment, not from the package.
- No `.NET` source, csproj, or runtime behavior was changed.
