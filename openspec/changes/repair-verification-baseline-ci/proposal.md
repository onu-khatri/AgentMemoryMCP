## Why

The repository's own verification chain does not run on `main` (`eb67afd`). The first CI step restores a solution file that no longer exists (`AgentMemoryMCP.slnx`; the solution is `AgentMcpHelper.slnx`), so no CI test step is ever reached; CI also never invokes the 248-test `AspNetIntelligence.Tests` project, and the observability asset-ownership script throws on a removed host project. Locally, 28 of 527 executed tests fail from three mechanical root causes: 19 integration process tests launch a host binary name the build no longer copies (`AgentSession.MCP.StdioHost`), 6 canonical-storage compatibility tests require the removed solution marker, and 3 architecture tests disagree with the real project graph. Until these are repaired, every later claim about observability or new coverage is indistinguishable from a pre-existing failure, and 25 aborted tests hide unknown behaviour.

This change is batch B0 of the session audit (`review-gaps-tests-observability`, clusters C-01, C-02, C-03, C-04, C-05, C-26; 15 raw findings) and carries the user-approved decisions D4, D5, D6 and D8. It changes no product behaviour and adds no new capability.

## What Changes

- **Integration test process harness (C-01, CODE-02/TEST-01, CODE-19):** the host launched by `McpProcess` is selected per host (`SessionHost` for the 6 session tools, `MemoryHost` for the 20 `memory_*` tools) so each process test launches the host that owns the tools it calls (both hosts against one storage root when a test spans both surfaces), and the test build copies both hosts into `worker/`; the launch precondition fails fast with a clear message; the copy target/items stop using the retired `StdioHost` names; protocol discovery asserts the per-host exact sets (6 + 20 = 26 unique names).
- **Canonical-storage compatibility fixture lookup (C-03, TEST-02):** the repository-root lookup accepts the current solution file name (`AgentMcpHelper.slnx`, with the same legacy fallback the architecture graph already uses) instead of the removed one.
- **Architecture policy and graph (C-05, TEST-03/TEST-37, CODE-08 with D5):** the policy matrix is refreshed to the real graph (unit-test role referencing the two hosts that publish the module registration descriptors; hosts referencing the module contracts their compiled assemblies already reference); the hard-coded project-reference counts are replaced by policy-derived values; the hard-coded `net11.0`/`CONFIGURATION` assembly scan is replaced by solution-derived, build-derived paths and widened to every contracts assembly the forbidden-type policy is defined for; violation sources report the real solution file name. The `AspNetIntelligence → DatabaseQuery` implementation reference stays and is recorded as an approved, documented exception in the architecture documentation and the in-flight `standalone-mcp-platform-foundation` spec wording (D5).
- **Observability asset-ownership gate (C-04, CODE-03/TEST-09):** the script reads the central package pin (`Directory.Packages.props`, central package management) instead of the removed `StdioHost` project and per-`PackageReference` versions, and still verifies at least one production project consumes each pinned `OnuObservability.*` package.
- **CI workflow (C-02, CODE-01/TEST-04..09 with D6 and D8):** every path resolves (`AgentMcpHelper.slnx`, SDK `11.0.x` matching `global.json`), `AspNetIntelligence.Tests` is added, coverage is collected and uploaded with **no** threshold, and steps that reference absent artifacts (`EndToEndTests` project, `src/AgentSession.MCP.StdioHost`, `deploy/Dockerfile`) plus their `if-no-files-found: error` upload globs are removed with an explicit `# re-add in <change>` comment (D6).
- **Stale baseline-capture script (C-26, CODE-27):** `scripts/Capture-StandaloneFoundationBaseline.ps1` targets the removed `StdioHost` project, `.mcp/server.json` and the monolith-era source layout; it is retired instead of being silently kept broken (see design.md — decision D-B0-12).
- **Cross-change documentation corrections authorized by D4/D5:** the in-flight `standalone-mcp-modular-solution-foundation` task claims that state an `EndToEndTests` project exists (tasks 2.3 and 9.5) and the `Modules SHALL NOT depend on another module's implementation` sentence are corrected to reflect reality and the approved exception.

## Capabilities

### New Capabilities

- `verification-baseline`: the repository's verification entries — the solution file name, the integration process harness, the architecture policy and graph, the observability asset-ownership gate, and the CI workflow — resolve only paths that exist, execute every test project in the solution, and report failures truthfully instead of failing for environment or naming reasons.

### Modified Capabilities

- *(none)* — no requirement of the ten specs under `openspec/specs/` changes; the D5 wording correction targets an in-flight change's delta spec, not a main spec, and is carried as a documentation task.

## Impact

- Tests and harness: `tests/AgentSession.MCP.IntegrationTests/{McpProcess.cs, AgentSession.MCP.IntegrationTests.csproj, CanonicalStorageCompatibilityTests.cs, McpSessionTests.cs, CanonicalMemoryTests.cs}`, `tests/AgentSession.MCP.ArchitectureTests/{ArchitecturePolicy.cs, ArchitectureGraphTests.cs, RepositoryGraph.cs}`.
- CI: `.github/workflows/ci.yml`.
- Tooling: `scripts/Test-AgentMemoryObservabilityAssetOwnership.ps1`, `scripts/Capture-StandaloneFoundationBaseline.ps1` (retired), `.gitattributes` (LF line endings for the hashed `observability/**` assets, D21).
- Documentation: `docs/architecture/project-map.md` (dependency matrix aligned to every `ArchitecturePolicy.AllowedProductionReferences` row, including the `Protocol`/host/`DatabaseQuery*` rows and the approved exception, D5/D14), `openspec/changes/standalone-mcp-modular-solution-foundation/specs/standalone-mcp-platform-foundation/spec.md` (one sentence, D5) and `openspec/changes/standalone-mcp-modular-solution-foundation/tasks.md` (tasks 2.3 and 9.5, D4).
- No production source, no dependency, no persistence schema, no MCP tool contract and no runtime configuration changes. No worktree is created by this change; implementation happens on the working branch chosen by the delivery owner.
- Out of scope and explicitly deferred: building an `EndToEndTests` project, a standalone Streamable HTTP host, `deploy/Dockerfile`/Compose, any observability behaviour change, any new test coverage, and cleaning the remaining documentation/tool-count drift (later batches B1–B4).
