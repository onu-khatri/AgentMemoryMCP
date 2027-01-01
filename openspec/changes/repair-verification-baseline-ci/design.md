## Context

See `proposal.md` — *Why* for the measured state (`main` @ `eb67afd`): 527 tests executed / 494 passed / 28 failed (19 process-launch, 6 repository-marker, 3 architecture-policy), 5 skipped behind live-service gates, `dotnet restore AgentMemoryMCP.slnx` → `MSB1009`, and an asset-ownership script that throws on a removed project. Evidence: `.tmp/sessions/20261230-092554-review-gaps-tests-observability/audit/test-baseline.md`, `audit/logs/test-*.log`, `audit/00-gap-inventory.md` §2–§4.2.

Constraints that shape the approach:

- No production code, no dependency, no persisted schema and no MCP tool contract changes. Only test-harness, architecture-test, CI, script and two cross-change documentation corrections.
- `global.json` pins SDK `11.0.101` (`rollForward: latestPatch`, `allowPrerelease: false`) and `Directory.Build.props` targets `net11.0`; the CI matrix currently pins `10.0.x`.
- Central package management is on (`Directory.Packages.props:3`), so no `PackageReference` carries a `Version` attribute.
- The architecture policy in `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs` is the enforced authority for the project/package/assembly matrix; `docs/architecture/project-map.md` documents it.
- Run commands are executed by the delivery owner from the repository root; this planning step ran none of them.

## Goals / Non-Goals

**Goals:**

- Every verification entry resolves a path that exists (solution, host binary, repository marker, package version pin, script inputs).
- `dotnet build AgentMcpHelper.slnx -c Release` → 0 errors; the five test projects in `AgentMcpHelper.slnx` run with 0 failed and the 5 live-gated tests still skipped; the architecture policy enforces the real graph without magic numbers.
- `.github/workflows/ci.yml` is executable from a clean checkout, runs every test project, publishes coverage without a threshold, and contains no executable reference to an absent artifact.

**Non-Goals:**

- Creating `tests/AgentSession.MCP.EndToEndTests`, a Streamable HTTP host, `deploy/Dockerfile`/Compose, or re-pointing the published-binary smoke (deferred; comments in the workflow name the follow-up batch).
- Any observability behaviour change (C-08…C-13, C-27, C-30), any new test coverage (C-14…C-16, C-20, C-28…C-34), or the remaining documentation/tool-count drift (C-24), dead-code cleanup (C-37/D10), or the `net11.0` literals in `IntegrationTests.csproj` (C-37) and `RepositoryGraph.cs` beyond the paths this change must touch.
- Re-capturing the frozen baselines under `openspec/changes/standalone-mcp-modular-solution-foundation/evidence/baselines/`.

## Decisions

### D-B0-01 — Harness host identity: one constant plus a fail-fast precondition

`McpProcess` (`tests/AgentSession.MCP.IntegrationTests/McpProcess.cs:41-42`) builds the launch arguments from three paths under `AppContext.BaseDirectory/worker`. The build copies `AgentSession.MCP.SessionHost` there (`AgentSession.MCP.IntegrationTests.csproj:28-41`).

Chosen: declare the launched assembly name once (`AgentSession.MCP.SessionHost`) in `McpProcess`, derive the runtimeconfig/deps/dll paths from it, and check that the `.dll` (and `.runtimeconfig.json`) exist before `Process.Start`, throwing a message that names the expected file and lists the files present in `worker/`. Rename the MSBuild target/items from `CopyWorkerAndStdioHost`/`StdioHostFiles` to `CopyWorkerAndSessionHost`/`HostFiles` (also retires the stale identifier from the audit's CODE-19).

Alternative rejected: pass the name from MSBuild through generated assembly metadata. It removes the duplicated literal, but adds a build-time codegen step for one string; the precondition converts any future drift into an immediate, self-describing failure instead of a 30-second silent read timeout.

Addendum (plan v2, after the implementation lane hit the recovered tests): the product ships two module hosts — `SessionHost` exposes the 6 session tools, `MemoryHost` exposes the 20 `memory_*` tools (26 in total). `McpProcess` therefore maps a host selector to the assembly name it launches, the integration-test build copies both hosts into `worker/`, and each process test launches the host that owns the tools it calls (both hosts against one storage root when a test spans both surfaces). The fail-fast precondition applies to both host names. No production code changes.

### D-B0-02 — Repository-root marker: dual-name lookup, no shared helper yet

`CanonicalStorageCompatibilityTests.FindRepositoryRoot()` (`:186-199`, marker at `:192`) requires the removed `AgentMemoryMCP.slnx`. `RepositoryGraph.Load` (`tests/AgentSession.MCP.ArchitectureTests/RepositoryGraph.cs:51-58`) already prefers `AgentMcpHelper.slnx` and falls back to the legacy name.

Chosen: mirror that dual-name lookup in the compatibility test (prefer `AgentMcpHelper.slnx`, fall back to `AgentMemoryMCP.slnx`, still require the `openspec` directory) and add a guard that the resolved fixture directory exists and is non-empty, failing with the resolved path.

Alternative rejected: extract one shared helper consumed by both test projects. It needs a linked source file or a new shared test-support project, which is more surface than the duplication it removes; revisit when the fixture consumer moves (later batches).

### D-B0-03 — Unit-test role: refresh the matrix for the two descriptor-owning hosts

`tests/AgentSession.MCP.UnitTests` references `SessionHost` and `MemoryHost` (`AgentSession.MCP.UnitTests.csproj:13-14`) and uses their `SessionModuleRegistrationDescriptor` / `AgentMemoryModuleRegistrationDescriptor` (`SessionContractShapeTests.cs:8`, `AgentMemoryContractShapeTests.cs:5`). The policy forbids both edges (`ArchitecturePolicy.cs:89-93` exact set, `:238` allowed assembly set).

Chosen: refresh the matrix. For the unit-test role add exactly `AgentSession.MCP.SessionHost` and `AgentSession.MCP.MemoryHost` to both the exact project set (`UnitTestProjects`, now 6 entries matching the csproj) and the allowed target assembly set; update the negative theory `Unit_tests_reject_unapproved_host_implementation_and_provider_edges` (`ArchitectureGraphTests.cs:128-148`) by removing those two rows and adding a positive assertion that both are accepted while `Hosting`, `Protocol`, `Infrastructure`, `ServiceDefaults`, `AspNetIntelligenceHost`, `DatabaseQueryHost` and `Qdrant.Client` stay rejected.

Alternative rejected: move the two descriptor-shape test classes to `ContractTests`. The contract-test role is restricted to `Protocol`, `SessionHost`, `MemoryHost` (`ArchitecturePolicy.cs:243,307`) and widening it to contracts assemblies belongs to the contract-manifest work (C-20 / B2); doing it here would couple B0 to B2.

Side effect to state honestly: `CoreAndContractAssemblies` (the unit-test allowed assembly set) becomes more mislabelled. Its rename/split is the approved D10 item in the later hygiene batch; this change only adds the two host assembly names.

### D-B0-04 — Host assemblies legitimately reference their module contracts

The compiled `*Host` assemblies reference their module `*.Contracts` assembly (observed `ASSEMBLY_EDGE` violations at `audit/logs/test-ArchitectureTests.log:30-32`); the host csproj files do not reference the contracts project directly, so only the assembly rule fires.

Chosen: add each host's own contracts assembly to its `AllowedProductionReferences` row — `SessionHost` += `Session.Contracts`, `MemoryHost` += `AgentMemory.Contracts`, `AspNetIntelligenceHost` += `AspNetIntelligence.Contracts` (`DatabaseQueryHost` already lists its contracts at `:71`). Mirror the three host rows in `docs/architecture/project-map.md:46-48` so the documented matrix and the enforced matrix say the same thing.

Alternative rejected: force the hosts to stop touching contract types (would require re-designing the module registration descriptors — a redesign, not a baseline repair).

### D-B0-05 — No hard-coded reference counts

`ArchitectureGraphTests.cs:120-123` asserts `4` unit-test and `6` integration-test project references. `EvaluateExactProjectSet` already proves the exact set.

Chosen: expose the unit-test and integration-test exact project sets from `ArchitecturePolicy` (`UnitTestProjects`, `IntegrationTestProjects`) and assert each role's graph reference set equals its policy set (count derived, not literal). Correction (recorded after implementation): the integration-test role does have an exact-set rule — `EvaluateExactProjectSet` maps `ProjectRole.IntegrationTests` to `IntegrationTestProjects` (`ArchitecturePolicy.cs:325`) — so the implementation exposes both sets and asserts set equality in `ArchitectureGraphTests.cs` rather than using a literal `6`.

Alternative rejected: delete the assertions. The exact set is already enforced, but keeping a named assertion documents intent and fails loudly if a future policy edit is made in only one place.

### D-B0-06 — Architecture checks derive build output paths from the build

`RepositoryGraph.cs:71` reads the `CONFIGURATION` environment variable (default `Release`) and hard-codes `net11.0` at `:85`; `ArchitectureGraphTests.TargetAssemblyPaths()` (`:108-113`) hard-codes three `bin/Release/net11.0/...` paths.

Chosen: derive configuration and target framework from the running test assembly's own location (`.../bin/<configuration>/<targetFramework>/`), take the repository root by walking up from `AppContext.BaseDirectory`, and build every production assembly path as `<repo>/<projectDir>/bin/<configuration>/<targetFramework>/<assembly>.dll`. Remove the `CONFIGURATION` environment-variable dependence. When a derived assembly is missing, the failure message names the derived path.

Alternative rejected: emit `$(Configuration)`/`$(TargetFramework)` as assembly metadata from the test csproj. It is more precise but adds build plumbing for values the output path already encodes.

### D-B0-07 — Forbidden-type scan target set: Core plus every contracts assembly

`TargetAssemblyPaths()` scans `Core`, `Session.Contracts` and `AgentMemory.Contracts` only, so `AspNetIntelligence.Contracts` and `DatabaseQuery.Contracts` are never checked against `ContractBoundaryPolicy.ForbiddenReferences` (`ContractBoundaryPolicy.cs:5-15`).

Chosen: enlarge the scanned set to the platform core plus all four `*.Contracts` assemblies, enumerated from the solution graph (every production project whose assembly name is `AgentSession.MCP.Core` or ends with `.Contracts`). Module implementations, `Protocol`, `Hosting` and `ServiceDefaults` are excluded because they legitimately reference the MCP SDK, observability packages and ASP.NET host types that the forbidden list names; their edges remain governed by the project/assembly/package matrix.

Alternative rejected: per-assembly forbidden lists for every production project. It is the right end state if a leak is ever found in a module implementation, but it invents policy nobody has approved.

### D-B0-08 — CI coverage: collect and publish, no threshold (D8)

Chosen: add `--collect:"XPlat Code Coverage"` to each of the five test steps (every test project already references `coverlet.collector`: UnitTests, ArchitectureTests, ContractTests, `AspNetIntelligence.Tests`, IntegrationTests), add one coverage artifact upload over the produced `coverage.cobertura.xml` files, and add no threshold step and no coverage percentage condition anywhere. The implementer confirms the produced path locally on one project before fixing the glob.

Alternative rejected: a line-coverage threshold now (approved D8 says collect only until B2 adds the tests) or a third-party coverage action (new dependency, not needed).

### D-B0-09 — CI deferred steps carry a comment naming the follow-up batch (D6)

Chosen: in `.github/workflows/ci.yml`

- solution name: `AgentMemoryMCP.slnx` → `AgentMcpHelper.slnx` at `:41, 46, 48, 67, 124, 125, 201, 202`;
- SDK: `dotnet-version: 10.0.x` → `11.0.x` at `:39, 109, 198` (matches `global.json` and `installer.yml:29`);
- add an `AspNetIntelligence.Tests` test step next to the other test steps and its `*.trx` glob in the upload list;
- remove the `End-to-end tests` step (`:57-58`), the `Release publish (self-contained)` and `Launched-binary MCP smoke` steps (`:59-65`), the `Docker capability` and `Container build` steps (`:68-87`), and the upload globs they produced (`:97-99`) — replacing each removed block with a short comment of the form `# re-add in the B4 change (deploy / standalone host / end-to-end layer)`; drop the now-unused `executable` matrix key (`:31, 34`).

Consequence: `container-build-evidence.txt` no longer exists, so it must leave the upload glob list together with the steps that wrote it; leaving it would break `if-no-files-found: error`.

Alternatives rejected: keeping the steps behind `continue-on-error` (hides failure; rejected by D6) or creating the absent artifacts first (couples B0 to B4).

### D-B0-10 — Asset-ownership script reads the central pin

Chosen: replace the removed-project read (`scripts/Test-AgentMemoryObservabilityAssetOwnership.ps1:60-66`) with a read of `Directory.Packages.props`: select `PackageVersion` elements whose `Include` starts with `OnuObservability.`, require one unique version equal to `asset-ownership.json` `sourcePackageVersion`, and additionally require that each such package is referenced by at least one `src/**/*.csproj` so an orphan pin cannot satisfy the check. Keep the existing manifest, hash, ownership and expected-path checks and the JSON summary output unchanged.

Alternative rejected: `dotnet msbuild -getProperty` on a host project (needs a restore/build, slower, and the answer for a version is the central pin anyway).

### D-B0-11 — Two cross-change documentation corrections (D4, D5)

Chosen, as single-sentence edits in the in-flight change's own files:

- `openspec/changes/standalone-mcp-modular-solution-foundation/specs/standalone-mcp-platform-foundation/spec.md:65`: after "Modules SHALL NOT depend on another module's implementation." record the single approved exception (`AgentSession.MCP.AspNetIntelligence` → `AgentSession.MCP.DatabaseQuery`, implementation and contracts) and that every other module-to-module implementation reference stays prohibited; make the matching qualifier in the scenario at `:77-80`. This keeps the requirement text consistent with `ArchitecturePolicy.cs:61` as approved in D5.
- `openspec/changes/standalone-mcp-modular-solution-foundation/tasks.md:12` (2.3) and `:66` (9.5): both are checked claims that an `EndToEndTests` project exists. Un-check them and append a parenthetical stating what was delivered and that the E2E project is deferred to the B4 change, so the record stops asserting an undelivered layer (approved D4).

### D-B0-12 — Retire the stale baseline-capture script (needs a nod)

`scripts/Capture-StandaloneFoundationBaseline.ps1` (623 lines) restores/builds `AgentMemoryMCP.slnx` (`:402, 407`), packs and publishes `src/AgentSession.MCP.StdioHost` (`:418-419`), reads `.mcp/server.json` (`:234`), expects the 26-tool monolith surface and classifies the monolith-era `AgentSession.MCP/...` source layout (`:127-185`). It cannot run and it is the only producer of the frozen baselines under `openspec/changes/standalone-mcp-modular-solution-foundation/evidence/baselines/`.

Chosen (default): delete the script in this change; git history keeps it, and MCP/asset tooling references elsewhere are already name-only. Alternative: re-point it to the four per-module hosts — that is a real re-capture effort (multi-host tool discovery, new manifest, new evidence tree) that belongs to the evidence-refresh item, not to a baseline repair. **Flagged for confirmation before apply** (see *Open Questions*).

### D-B0-13 — Verify the format gate before trusting it

`dotnet format AgentMemoryMCP.slnx --verify-no-changes` (`ci.yml:46`) has never run in CI (the job died at restore). Chosen: the implementer runs it locally after retargeting to `AgentMcpHelper.slnx`; if it reports pre-existing formatting drift, stop and report it rather than reformatting unrelated files in this change.

## Risks / Trade-offs

- **Recovered tests may fail for real reasons (audit R2)** → the 19 process tests and 6 compatibility tests have never asserted; any new failure is a discovered defect. Report it with its evidence; do not weaken or skip the test to keep the gate green, and do not expand this change's scope without a decision.
- **Architecture drift behind the first failures (audit R3)** → the first `AssertNoViolations` hides later drift; broadening the scan may reveal more. Same response: report, do not silence by shrinking the policy.
- **Coverage glob mismatch** → `--collect:"XPlat Code Coverage"` output is per-run (`TestResults/<guid>/coverage.cobertura.xml`). Verify the produced path locally before fixing the upload glob; prefer `if-no-files-found: error` so a silent loss is visible.
- **Deleting the capture script removes the only baseline producer** → accepted by D-B0-12; the produced baselines are frozen evidence of a closed change and the generating script stays in git history. `openspec/changes/standalone-mcp-modular-solution-foundation/evidence/baseline-verification.md:21` still names the script as the producer — a provenance sentence about a past run, left untouched.
- **Build/CI advisories stay** → `System.Security.Cryptography.Pkcs 9.0.4` raises `NU1902`/`NU1903` (10 + 10 warnings) and 28 `NU1510` warnings; these are warnings, not errors, and no approved scope item covers them. The `--vulnerable` scan step reports them without failing.
- **Platform coverage gap** → the baseline was measured on Windows only; CI also runs `ubuntu-latest` and the architecture path comparer is OS-aware (`ArchitecturePolicy.cs:20-22`). The derived build-output path (D-B0-06) must be platform-neutral; no local Linux run is available, so the first CI run is the evidence.
- **Two test helpers copied into one `worker/` folder** → `TestWorker` and the host outputs have shared it since before this change; the harness now names the host it launches, and the precondition reports the folder contents if that ever collides.

## Migration Plan

No runtime migration, no persisted state, no schema, no deployment step. The change is a set of file edits plus one script deletion, reversible by reverting the commit. Verification order: (1) local build and the five test projects, (2) the ownership script, (3) the workflow path grep, (4) a real CI run on push.

## Open Questions

- **D-B0-12 (resolved):** confirmed by the user at proposal approval — delete `scripts/Capture-StandaloneFoundationBaseline.ps1` rather than re-pointing it to the per-module hosts (implemented in task 5.1; Plan A9).
- **Format gate outcome (D-B0-13) (resolved):** `dotnet format AgentMcpHelper.slnx --verify-no-changes` exited 0 during implementation (task 4.6), so no formatting drift or separate remedy was needed.
